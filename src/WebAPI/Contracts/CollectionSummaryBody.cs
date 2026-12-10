using CompanyScorecard.Application.Features.Collections.Queries.GetCollectionSummary;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>CollectionSummary</c> (spec 0012 Req 4): tutarlar kuruşsuz
/// (<c>AwayFromZero</c>), değişmez kültür; önyüz aritmetik yapmaz.
/// </summary>
public sealed class CollectionSummaryBody
{
    /// <summary>Bu ay, YYYY-AA.</summary>
    public required string Month { get; init; }

    public required string CollectedWhole { get; init; }

    public required int CollectedCount { get; init; }

    public required string OverdueWhole { get; init; }

    public required int OverdueCount { get; init; }

    public required string PendingWhole { get; init; }

    public required int PendingCount { get; init; }

    public static CollectionSummaryBody From(CollectionSummaryResponse summary) =>
        new()
        {
            Month = summary.Month,
            CollectedWhole = summary.CollectedWhole,
            CollectedCount = summary.CollectedCount,
            OverdueWhole = summary.OverdueWhole,
            OverdueCount = summary.OverdueCount,
            PendingWhole = summary.PendingWhole,
            PendingCount = summary.PendingCount,
        };
}
