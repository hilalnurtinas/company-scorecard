using CompanyScorecard.Application.Features.Imports.Quotes;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary><c>contracts/openapi.json</c> → <c>QuoteImportSampleRow</c> (spec 0022 Req 5).</summary>
public sealed class QuoteImportSampleRowBody
{
    public required string CustomerTitle { get; init; }

    public required string Subject { get; init; }

    /// <summary>Kuruşsuz tam tutar (AwayFromZero), değişmez kültür.</summary>
    public required string AmountWhole { get; init; }

    public required DateOnly QuoteDate { get; init; }

    public required DateOnly SentDate { get; init; }

    public required string AssigneeName { get; init; }
}

/// <summary><c>contracts/openapi.json</c> → <c>QuoteImportPreview</c> (spec 0022 Req 5): hiçbir şey yazılmadı.</summary>
public sealed class QuoteImportPreviewBody
{
    public required bool Valid { get; init; }

    public required int QuoteCount { get; init; }

    /// <summary>Geçerli satırların toplamı, kuruşsuz (AwayFromZero).</summary>
    public required string TotalWhole { get; init; }

    public required IReadOnlyList<string> IgnoredColumns { get; init; }

    public required IReadOnlyList<QuoteImportSampleRowBody> Sample { get; init; }

    public required IReadOnlyList<ImportCellErrorBody> Errors { get; init; }

    public required int MoreErrorCount { get; init; }

    /// <summary>Olası tekrarlar (uyarı; aktarımı onaysız engeller).</summary>
    public required IReadOnlyList<ImportCellErrorBody> Duplicates { get; init; }

    public required int MoreDuplicateCount { get; init; }

    public static QuoteImportPreviewBody From(QuoteImportPreviewResponse r) =>
        new()
        {
            Valid = r.Valid,
            QuoteCount = r.QuoteCount,
            TotalWhole = r.TotalWhole,
            IgnoredColumns = r.IgnoredColumns,
            Sample =
            [
                .. r.Sample.Select(s => new QuoteImportSampleRowBody
                {
                    CustomerTitle = s.CustomerTitle,
                    Subject = s.Subject,
                    AmountWhole = s.AmountWhole,
                    QuoteDate = s.QuoteDate,
                    SentDate = s.SentDate,
                    AssigneeName = s.AssigneeName,
                }),
            ],
            Errors = [.. r.Errors.Select(ImportCellErrorBody.From)],
            MoreErrorCount = r.MoreErrorCount,
            Duplicates = [.. r.Duplicates.Select(ImportCellErrorBody.From)],
            MoreDuplicateCount = r.MoreDuplicateCount,
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>QuoteImportResult</c> (spec 0022 Req 6).</summary>
public sealed class QuoteImportResultBody
{
    public required bool Imported { get; init; }

    public required int ImportedCount { get; init; }

    public required IReadOnlyList<ImportCellErrorBody> Errors { get; init; }

    public required int MoreErrorCount { get; init; }

    public required IReadOnlyList<ImportCellErrorBody> Duplicates { get; init; }

    public required int MoreDuplicateCount { get; init; }

    public static QuoteImportResultBody From(QuoteImportResultResponse r) =>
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
