using CompanyScorecard.Application.Features.Collections.Queries.GetCollectPreview;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>CollectPreview</c> (spec 0012 Req 7): kalan tutar ve gerçekleşme ayı
/// sunucudan gelir; önyüz hesaplamaz (yasak 7).
/// </summary>
public sealed class CollectPreviewBody
{
    /// <summary>Satır tutarı − tahsil edilen; tam tahsilatta 0.00.</summary>
    public required string Remaining { get; init; }

    /// <summary>YYYY-AA</summary>
    public required string ActualMonth { get; init; }

    public required bool PastMonth { get; init; }

    public required bool Partial { get; init; }

    public static CollectPreviewBody From(CollectPreviewResponse preview) =>
        new()
        {
            Remaining = preview.Remaining,
            ActualMonth = preview.ActualMonth,
            PastMonth = preview.PastMonth,
            Partial = preview.Partial,
        };
}
