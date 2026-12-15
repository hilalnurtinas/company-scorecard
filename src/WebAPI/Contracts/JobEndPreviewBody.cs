using CompanyScorecard.Application.Features.Jobs.Queries.GetJobEndPreview;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>JobEndPreview</c> (spec 0034 Req 3): silinecek ve kalacak satırların özeti,
/// sunucudan; önyüz tutar hesaplamaz (yasak 7). Tutarlar değişmez kültürde tam tutar, dönemler <c>YYYY-AA</c>.
/// </summary>
public sealed class JobEndPreviewBody
{
    /// <summary>YYYY-AA</summary>
    public required string EndPeriod { get; init; }

    /// <summary>Seçilebilecek en erken son ay, YYYY-AA.</summary>
    public required string EarliestPeriod { get; init; }

    /// <summary>Seçilebilecek en geç son ay (bu ay + 11), YYYY-AA.</summary>
    public required string LatestPeriod { get; init; }

    /// <summary>Plandan silinecek satır sayısı.</summary>
    public required int RemovedCount { get; init; }

    /// <summary>Tam tutar, değişmez kültür.</summary>
    public required string RemovedAmount { get; init; }

    /// <summary>Kalacak satır sayısı.</summary>
    public required int RemainingCount { get; init; }

    /// <summary>Tam tutar, değişmez kültür; = kalan satırların toplamı.</summary>
    public required string NewContractAmount { get; init; }

    /// <summary>Tahsil edilmiş satır sayısı (değişmez).</summary>
    public required int CollectedCount { get; init; }

    /// <summary>Tam tutar, değişmez kültür.</summary>
    public required string CollectedAmount { get; init; }

    public static JobEndPreviewBody From(JobEndPreviewResponse preview) =>
        new()
        {
            EndPeriod = preview.EndPeriod,
            EarliestPeriod = preview.EarliestPeriod,
            LatestPeriod = preview.LatestPeriod,
            RemovedCount = preview.RemovedCount,
            RemovedAmount = preview.RemovedAmount,
            RemainingCount = preview.RemainingCount,
            NewContractAmount = preview.NewContractAmount,
            CollectedCount = preview.CollectedCount,
            CollectedAmount = preview.CollectedAmount,
        };
}
