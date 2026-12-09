using CompanyScorecard.Application.Features.Quotes.Queries.GetQuoteSummary;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>QuoteSummary</c>. Tutarlar dizedir (değişmez kültür); önyüz
/// aritmetik yapmaz, yalnız biçimlendirir (plan R5).
/// </summary>
public sealed class QuoteSummaryBody
{
    /// <summary>Değişmez kültür, 2 ondalık.</summary>
    public required string OpenTotal { get; init; }

    /// <summary>Kuruşsuz, AwayFromZero.</summary>
    public required string OpenTotalWhole { get; init; }

    public required int OpenCount { get; init; }

    /// <summary>Açık teklif yoksa yok.</summary>
    public int? AverageAgeDays { get; init; }

    public static QuoteSummaryBody From(QuoteSummaryResponse summary) =>
        new()
        {
            OpenTotal = summary.OpenTotal,
            OpenTotalWhole = summary.OpenTotalWhole,
            OpenCount = summary.OpenCount,
            AverageAgeDays = summary.AverageAgeDays,
        };
}
