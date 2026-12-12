using System.Globalization;
using CompanyScorecard.Application.Common.Import;
using CompanyScorecard.Application.Features.Customers;
using CompanyScorecard.Domain.Customers;

namespace CompanyScorecard.Application.Features.Imports.Customers;

/// <summary>Hücre adresli hata (spec 0021 Req 8): <c>C14</c> ve neden. Değer tekrar edilmez (KVKK, Req 11).</summary>
public sealed record CellError(string Cell, string Message);

/// <summary>Dosyadan okunan bir müşteri satırı: satır numarası, alanlar ve alanların hücre adresleri.</summary>
public sealed record CustomerImportRow(
    int RowNumber,
    string Title,
    string? ContactName,
    string? Email,
    string? Phone,
    IReadOnlyList<string?>? Tags,
    IReadOnlyDictionary<string, string> CellOf
) : ICustomerFields;

/// <summary>Sayfanın okunmuş hâli: satırlar, okunmayan sütunlar ve hücre (formül) hataları.</summary>
public sealed record CustomerImportSheetResult(
    IReadOnlyList<CustomerImportRow> Rows,
    IReadOnlyList<string> IgnoredColumns,
    IReadOnlyList<(int Row, CellError Error)> CellErrors
);

/// <summary>
/// Başlık eşleme ve satır okuma (spec 0021 Req 4–6) — saf, Excel kütüphanesinden bağımsız. Başlıklar Türkçe
/// büyük/küçük harf ve boşluk farkı gözetmeden eşleşir; sıra serbest. Formül hücresi satırın hatasıdır.
/// </summary>
public static class CustomerImportSheet
{
    public const string TitleHeader = "Unvan";
    public const string ContactHeader = "Yetkili kişi";
    public const string EmailHeader = "E-posta";
    public const string PhoneHeader = "Telefon";
    public const string TagsHeader = "Etiketler";

    public static IReadOnlyList<string> Headers { get; } =
    [TitleHeader, ContactHeader, EmailHeader, PhoneHeader, TagsHeader];

    public const string FormulaMessage = "Formül içeren hücre kabul edilmez.";

    public const int MaxIgnoredColumns = 20;

    /// <summary>Başlık eşlemesi (Req 4): ortak <see cref="ImportHeaders"/>; zorunlu yalnız Unvan.</summary>
    public static (
        IReadOnlyDictionary<string, string>? Columns,
        IReadOnlyList<string> Ignored,
        string? Error
    ) MapHeader(SpreadsheetRow header)
    {
        var map = ImportHeaders.Map(header, Headers, [TitleHeader]);
        return (map.Columns, map.Ignored, map.Error);
    }

    public static CustomerImportSheetResult ReadRows(
        IReadOnlyList<SpreadsheetRow> rows,
        IReadOnlyDictionary<string, string> columns,
        IReadOnlyList<string> ignored
    )
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(columns);
        var mapped = columns.Values.ToHashSet(StringComparer.Ordinal);
        List<CustomerImportRow> result = [];
        List<(int, CellError)> errors = [];
        foreach (var row in rows)
        {
            // Yalnız tanınan sütunları boş olan satır atlanır (Req 5).
            if (!row.Cells.Keys.Any(mapped.Contains))
            {
                continue;
            }

            var cellOf = columns.ToDictionary(
                c => c.Key,
                c => $"{c.Value}{row.RowNumber.ToString(CultureInfo.InvariantCulture)}",
                StringComparer.Ordinal
            );
            foreach (
                var (field, column) in columns.OrderBy(c => ImportHeaders.ColumnOrder(c.Value))
            )
            {
                if (row.Cells.TryGetValue(column, out var cell) && cell.IsFormula)
                {
                    errors.Add((row.RowNumber, new CellError(cellOf[field], FormulaMessage)));
                }
            }

            string? Value(string field) =>
                columns.TryGetValue(field, out var column)
                && row.Cells.TryGetValue(column, out var cell)
                && !cell.IsFormula
                    ? cell.Text
                    : null;

            var tags = Value(TagsHeader);
            result.Add(
                new CustomerImportRow(
                    row.RowNumber,
                    Value(TitleHeader) ?? string.Empty,
                    Value(ContactHeader),
                    Value(EmailHeader),
                    Value(PhoneHeader),
                    tags is null ? null : [.. tags.Split(',')],
                    cellOf
                )
            );
        }

        return new CustomerImportSheetResult(result, ignored, errors);
    }
}
