using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Import;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Customers;
using CompanyScorecard.Domain.Customers;

namespace CompanyScorecard.Application.Features.Imports.Customers;

/// <summary>Doğrulanmış dosya: geçerli satırlar, ilk 200 hata ve kalan hata sayısı, okunmayan sütunlar.</summary>
public sealed record CustomerImportCheck(
    IReadOnlyList<CustomerImportRow> Rows,
    IReadOnlyList<CellError> Errors,
    int MoreErrorCount,
    IReadOnlyList<string> IgnoredColumns
)
{
    public bool IsValid => Errors.Count == 0;
}

/// <summary>
/// Dosyanın okunması ve bütün satırların doğrulanması (spec 0021 Req 3–8). Alan kuralları ve iletiler müşteri
/// kartıyla aynıdır (<see cref="CustomerFieldsValidator"/>, spec 0005 — tek kaynak; plan R2). Hiçbir şey yazmaz.
/// Dosya bütünüyle reddedilirse <see cref="ImportFileRejectedException"/>.
/// </summary>
public sealed class CustomerImportValidation(
    ISpreadsheetReader reader,
    ICustomerRepository customers
)
{
    public const long MaxFileBytes = 5L * 1024 * 1024;
    public const int MaxErrors = 200;

    public const string UnreadableMessage =
        "Dosya okunamadı. Yalnız .xlsx biçiminde, makrosuz Excel dosyası yükleyin.";
    public const string TooLargeMessage = "Dosya 5 MB'tan büyük.";
    public const string TooManyRowsMessage = "Dosyada 10.000'den fazla satır var.";
    public const string NoRowsMessage = "Dosyada aktarılacak satır yok.";
    public const string ExistingTitleMessage = "Bu unvanla bir müşteri zaten var.";

    private static readonly CustomerFieldsValidator Validator = new();

    private static readonly Dictionary<string, string> FieldHeaders = new(StringComparer.Ordinal)
    {
        [nameof(ICustomerFields.Title)] = CustomerImportSheet.TitleHeader,
        [nameof(ICustomerFields.ContactName)] = CustomerImportSheet.ContactHeader,
        [nameof(ICustomerFields.Email)] = CustomerImportSheet.EmailHeader,
        [nameof(ICustomerFields.Phone)] = CustomerImportSheet.PhoneHeader,
        [nameof(ICustomerFields.Tags)] = CustomerImportSheet.TagsHeader,
    };

    public async Task<CustomerImportCheck> CheckAsync(
        Stream file,
        long length,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(file);
        if (length > MaxFileBytes)
        {
            throw new ImportFileRejectedException(TooLargeMessage);
        }

        var read = reader.Read(file, SpreadsheetLimits.Default);
        switch (read.Rejection)
        {
            case SpreadsheetRejection.None:
                break;
            case SpreadsheetRejection.TooManyRows:
                throw new ImportFileRejectedException(TooManyRowsMessage);
            default:
                throw new ImportFileRejectedException(UnreadableMessage);
        }

        if (read.Header is null)
        {
            throw new ImportFileRejectedException(NoRowsMessage);
        }

        var (columns, ignored, headerError) = CustomerImportSheet.MapHeader(read.Header);
        if (headerError is not null || columns is null)
        {
            throw new ImportFileRejectedException(headerError ?? NoRowsMessage);
        }

        var sheet = CustomerImportSheet.ReadRows(read.Rows, columns, ignored);
        if (sheet.Rows.Count == 0)
        {
            throw new ImportFileRejectedException(NoRowsMessage);
        }

        var existing = await customers.ListTitleKeysAsync(cancellationToken);
        return Validate(sheet, existing);
    }

    /// <summary>Satır kuralları, dosya içi tekrar ve mevcut kartlarla çakışma; satır ve sütun sırasıyla.</summary>
    public static CustomerImportCheck Validate(
        CustomerImportSheetResult sheet,
        IReadOnlySet<string> existingTitleKeys
    )
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(existingTitleKeys);
        List<(int Row, CellError Error)> errors = [.. sheet.CellErrors];
        var formulaCells = sheet
            .CellErrors.Select(e => e.Error.Cell)
            .ToHashSet(StringComparer.Ordinal);
        var firstRowOfTitle = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var row in sheet.Rows)
        {
            var result = Validator.Validate(row);
            var titleValid = true;
            foreach (var failure in result.Errors)
            {
                if (!FieldHeaders.TryGetValue(failure.PropertyName, out var header))
                {
                    continue;
                }

                if (header == CustomerImportSheet.TitleHeader)
                {
                    titleValid = false;
                }

                // Sütun dosyada yoksa (yalnız Unvan zorunlu) hata Unvan hücresine düşmez; isteğe bağlı alan boştur.
                if (!row.CellOf.TryGetValue(header, out var cell) || formulaCells.Contains(cell))
                {
                    continue;
                }

                errors.Add((row.RowNumber, new CellError(cell, failure.ErrorMessage)));
            }

            if (!titleValid || formulaCells.Contains(row.CellOf[CustomerImportSheet.TitleHeader]))
            {
                continue;
            }

            var key = CustomerText.TitleKey(row.Title);
            var titleCell = row.CellOf[CustomerImportSheet.TitleHeader];
            if (firstRowOfTitle.TryGetValue(key, out var first))
            {
                errors.Add(
                    (row.RowNumber, new CellError(titleCell, $"Bu unvan {first}. satırda da var."))
                );
                continue;
            }

            firstRowOfTitle[key] = row.RowNumber;
            if (existingTitleKeys.Contains(key))
            {
                errors.Add((row.RowNumber, new CellError(titleCell, ExistingTitleMessage)));
            }
        }

        var ordered = errors
            .OrderBy(e => e.Row)
            .ThenBy(e => ColumnOrder(e.Error.Cell))
            .Select(e => e.Error)
            .ToList();
        return new CustomerImportCheck(
            sheet.Rows,
            [.. ordered.Take(MaxErrors)],
            Math.Max(0, ordered.Count - MaxErrors),
            sheet.IgnoredColumns
        );
    }

    private static int ColumnOrder(string cell) =>
        cell.TakeWhile(char.IsAsciiLetter).Aggregate(0, (acc, c) => (acc * 26) + (c - 'A' + 1));
}
