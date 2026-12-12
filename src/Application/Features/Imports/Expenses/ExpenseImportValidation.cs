using System.Globalization;
using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Import;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Expenses.Commands.CreateExpenses;
using CompanyScorecard.Application.Features.Expenses.Rules;
using CompanyScorecard.Application.Features.Imports.Customers;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Expenses;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Features.Imports.Expenses;

/// <summary>Doğrulanmış gider satırı: önizleme ve yazma için.</summary>
public sealed record ExpenseImportRow(
    int RowNumber,
    string CategoryName,
    ExpenseDraft Draft,
    bool PastPeriod
);

/// <summary>Doğrulanmış dosya: geçerli satırlar, ilk 200 hata ve olası tekrar (kalan sayılarıyla), okunmayan sütunlar.</summary>
public sealed record ExpenseImportCheck(
    IReadOnlyList<ExpenseImportRow> Rows,
    IReadOnlyList<CellError> Errors,
    int MoreErrorCount,
    IReadOnlyList<CellError> Duplicates,
    int MoreDuplicateCount,
    IReadOnlyList<string> IgnoredColumns
)
{
    public bool IsValid => Errors.Count == 0 && MoreErrorCount == 0;

    public bool HasDuplicates => Duplicates.Count > 0;

    public decimal Total => Rows.Sum(r => r.Draft.Amount);

    public int PastCount => Rows.Count(r => r.PastPeriod);
}

/// <summary>
/// Gider dosyasının okunması ve doğrulanması (spec 0023 Req 3–5). Alan kuralları ve iletiler gider formuyla aynıdır
/// (<see cref="ExpenseBusinessRules.FieldErrors"/>, spec 0019 — tek kaynak); kategori adı kategori kuralıyla
/// (<see cref="ExpenseCategoryName"/>) eşleşir. Hiçbir şey yazmaz. İletiler değeri tekrar etmez; açıklama loglanmaz.
/// </summary>
public sealed class ExpenseImportValidation(
    ISpreadsheetReader reader,
    IExpenseRepository expenses,
    IAssigneeLookup users,
    TimeProvider timeProvider
)
{
    public const string DateHeader = "Tarih";
    public const string CategoryHeader = "Kategori";
    public const string AmountHeader = "Tutar";
    public const string DescriptionHeader = "Açıklama";

    public static IReadOnlyList<string> Headers { get; } =
    [DateHeader, CategoryHeader, AmountHeader, DescriptionHeader];

    public static IReadOnlyList<string> RequiredHeaders { get; } =
    [DateHeader, CategoryHeader, AmountHeader];

    public const string UnknownCategoryMessage =
        "Bu adla gider kategorisi yok. Önce Giderler ekranında açın.";
    public const string DuplicateMessage =
        "Kurumda aynı tarih, kategori, tutar ve açıklamayla bir gider var.";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static readonly Dictionary<string, string> FieldHeaders = new(StringComparer.Ordinal)
    {
        [ExpenseBusinessRules.DateField] = DateHeader,
        [ExpenseBusinessRules.CategoryField] = CategoryHeader,
        [ExpenseBusinessRules.AmountField] = AmountHeader,
        [ExpenseBusinessRules.DescriptionField] = DescriptionHeader,
    };

    private static readonly UserRole[] Writers = [UserRole.Owner, UserRole.Finance];

    public async Task<ExpenseImportCheck> CheckAsync(
        Stream file,
        long length,
        Guid importerId,
        CancellationToken cancellationToken
    )
    {
        // Aktaranın güncel rolü Sahip ya da Finans olmalı (token rolü eski olabilir; 0022 review 1 L-1 dersi).
        var importer = await users.FindAsync(importerId, cancellationToken);
        if (importer is null || !Writers.Contains(importer.Role))
        {
            throw new AuthorizationException("Bu işlem için yetkiniz yok.");
        }

        var sheet = ImportFile.Read(reader, file, length, Headers, RequiredHeaders);
        var mapped = sheet.Columns.Values.ToHashSet(StringComparer.Ordinal);
        var rows = sheet.Rows.Where(r => r.Cells.Keys.Any(mapped.Contains)).ToList();
        if (rows.Count == 0)
        {
            throw new ImportFileRejectedException(ImportFile.NoRowsMessage);
        }

        var categories = await expenses.ListCategoryIndexAsync(cancellationToken);
        var existing = await expenses.ListDuplicateKeysAsync(cancellationToken);
        var today = OrganizationClock.Today(timeProvider);

        List<(int, string, CellError)> errors = [];
        List<(int, string, CellError)> duplicates = [];
        List<ExpenseImportRow> valid = [];
        foreach (var row in rows)
        {
            var cellOf = sheet.Columns.ToDictionary(
                c => c.Key,
                c => $"{c.Value}{row.RowNumber.ToString(Invariant)}",
                StringComparer.Ordinal
            );
            var rowErrors = new List<(int, string, CellError)>();
            void Fail(string header, string message) =>
                rowErrors.Add(
                    (row.RowNumber, cellOf[header], new CellError(cellOf[header], message))
                );
            bool HasError(string header) =>
                cellOf.TryGetValue(header, out var cell) && rowErrors.Any(e => e.Item2 == cell);

            SpreadsheetCell? Cell(string header)
            {
                if (
                    !sheet.Columns.TryGetValue(header, out var column)
                    || !row.Cells.TryGetValue(column, out var cell)
                )
                {
                    return null;
                }

                if (cell.IsFormula)
                {
                    Fail(header, CustomerImportSheet.FormulaMessage);
                    return null;
                }

                return cell;
            }

            var dateCell = Cell(DateHeader);
            var categoryCell = Cell(CategoryHeader);
            var amountCell = Cell(AmountHeader);
            var descriptionCell = Cell(DescriptionHeader);

            DateOnly? date = null;
            if (dateCell is not null)
            {
                if (ImportCells.TryDate(dateCell, out var parsed))
                {
                    date = parsed;
                }
                else
                {
                    Fail(DateHeader, ImportCells.DateFormatMessage(DateHeader));
                }
            }

            (Guid Id, string Name)? category = null;
            if (categoryCell is not null)
            {
                if (
                    ExpenseCategoryName.TryCreate(categoryCell.Text, out var name)
                    && categories.TryGetValue(name.Normalized, out var match)
                )
                {
                    category = match;
                }
                else
                {
                    Fail(CategoryHeader, UnknownCategoryMessage);
                }
            }

            var amountText = ImportCells.AmountText(amountCell);
            var descriptionText = descriptionCell?.Text;
            foreach (
                var (field, message) in ExpenseBusinessRules.FieldErrors(
                    date,
                    category?.Id ?? (categoryCell is null ? null : Guid.NewGuid()),
                    amountText,
                    descriptionText,
                    today
                )
            )
            {
                // Hücresi biçim, formül ya da eşleme hatası almış alan ikinci kez raporlanmaz.
                if (FieldHeaders.TryGetValue(field, out var header) && !HasError(header))
                {
                    if (cellOf.ContainsKey(header))
                    {
                        Fail(header, message);
                    }
                }
            }

            if (rowErrors.Count > 0)
            {
                errors.AddRange(rowErrors);
                continue;
            }

            ExpenseAmount.TryParse(amountText, out var amount, out _);
            var description = ExpenseDescription.Normalize(descriptionText);
            var draft = new ExpenseDraft(date!.Value, category!.Value.Id, amount, description);
            if (
                existing.Contains(
                    new ExpenseDuplicateKey(
                        draft.Date,
                        draft.CategoryId,
                        draft.Amount,
                        description ?? string.Empty
                    )
                )
            )
            {
                var cell = cellOf[DateHeader];
                duplicates.Add((row.RowNumber, cell, new CellError(cell, DuplicateMessage)));
            }

            valid.Add(
                new ExpenseImportRow(
                    row.RowNumber,
                    category.Value.Name,
                    draft,
                    ExpensePeriods.IsPast(Period.FromDate(draft.Date), today)
                )
            );
        }

        var (firstErrors, moreErrors) = ImportFile.Cap(errors);
        var (firstDuplicates, moreDuplicates) = ImportFile.Cap(duplicates);
        return new ExpenseImportCheck(
            errors.Count == 0 ? valid : [],
            firstErrors,
            moreErrors,
            errors.Count == 0 ? firstDuplicates : [],
            errors.Count == 0 ? moreDuplicates : 0,
            sheet.Ignored
        );
    }
}
