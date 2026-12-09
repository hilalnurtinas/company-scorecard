namespace CompanyScorecard.WebAPI.Contracts;

/// <summary><c>contracts/openapi.json</c> → <c>QuotePage</c>.</summary>
public sealed class QuotePageBody
{
    public required IReadOnlyList<QuoteBody> Items { get; init; }

    public required int Total { get; init; }

    public required int Page { get; init; }

    public required int PageSize { get; init; }
}
