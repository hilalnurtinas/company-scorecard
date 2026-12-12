using CompanyScorecard.Application.Features.Imports.Expenses;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary><c>contracts/openapi.json</c> → <c>ExpenseImportSampleRow</c> (spec 0023 Req 5).</summary>
public sealed class ExpenseImportSampleRowBody
{
    public required DateOnly Date { get; init; }

    public required string CategoryName { get; init; }

    /// <summary>Kuruşsuz tam tutar (AwayFromZero), değişmez kültür.</summary>
    public required string AmountWhole { get; init; }

    public string? Description { get; init; }
}

/// <summary><c>contracts/openapi.json</c> → <c>ExpenseImportPreview</c> (spec 0023 Req 5): hiçbir şey yazılmadı.</summary>
public sealed class ExpenseImportPreviewBody
{
    public required bool Valid { get; init; }

    public required int ExpenseCount { get; init; }

    /// <summary>Geçerli satırların toplamı, kuruşsuz (AwayFromZero).</summary>
    public required string TotalWhole { get; init; }

    /// <summary>Geçmiş aylara düşen gider sayısı (olay kaydında işaretlenir; BR-12).</summary>
    public required int PastCount { get; init; }

    public required IReadOnlyList<string> IgnoredColumns { get; init; }

    public required IReadOnlyList<ExpenseImportSampleRowBody> Sample { get; init; }

    public required IReadOnlyList<ImportCellErrorBody> Errors { get; init; }

    public required int MoreErrorCount { get; init; }

    public required IReadOnlyList<ImportCellErrorBody> Duplicates { get; init; }

    public required int MoreDuplicateCount { get; init; }

    public static ExpenseImportPreviewBody From(ExpenseImportPreviewResponse r) =>
        new()
        {
            Valid = r.Valid,
            ExpenseCount = r.ExpenseCount,
            TotalWhole = r.TotalWhole,
            PastCount = r.PastCount,
            IgnoredColumns = r.IgnoredColumns,
            Sample =
            [
                .. r.Sample.Select(s => new ExpenseImportSampleRowBody
                {
                    Date = s.Date,
                    CategoryName = s.CategoryName,
                    AmountWhole = s.AmountWhole,
                    Description = s.Description,
                }),
            ],
            Errors = [.. r.Errors.Select(ImportCellErrorBody.From)],
            MoreErrorCount = r.MoreErrorCount,
            Duplicates = [.. r.Duplicates.Select(ImportCellErrorBody.From)],
            MoreDuplicateCount = r.MoreDuplicateCount,
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>ExpenseImportResult</c> (spec 0023 Req 6).</summary>
public sealed class ExpenseImportResultBody
{
    public required bool Imported { get; init; }

    public required int ImportedCount { get; init; }

    public required IReadOnlyList<ImportCellErrorBody> Errors { get; init; }

    public required int MoreErrorCount { get; init; }

    public required IReadOnlyList<ImportCellErrorBody> Duplicates { get; init; }

    public required int MoreDuplicateCount { get; init; }

    public static ExpenseImportResultBody From(ExpenseImportResultResponse r) =>
        new()
        {
            Imported = r.Imported,
            ImportedCount = r.ImportedCount,
            Errors = [.. r.Errors.Select(ImportCellErrorBody.From)],
            MoreErrorCount = r.MoreErrorCount,
            Duplicates = [.. r.Duplicates.Select(ImportCellErrorBody.From)],
            MoreDuplicateCount = r.MoreDuplicateCount,
        };
}
