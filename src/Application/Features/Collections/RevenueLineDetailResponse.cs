using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;

namespace CompanyScorecard.Application.Features.Collections;

/// <summary>
/// Satır paneli (spec 0012 Req 5): tutarlar değişmez kültürde tam tutar (<c>416666.83</c>), dönem
/// <c>YYYY-AA</c>; durum ve gecikme günü kurumun bugününe göre hesaplanır (<see cref="RevenueLineState"/>);
/// tahsil edilmiş satırda tarih, not, kaydedenin adı ve kayıt zamanı; geçmiş eskiden yeniye.
/// </summary>
public sealed record RevenueLineDetailResponse(
    Guid Id,
    string JobNumber,
    string CustomerTitle,
    Guid QuoteId,
    string QuoteNumber,
    DateOnly WonDate,
    string Period,
    string Amount,
    RevenueLineDisplayStatus Status,
    int? OverdueDays,
    DateOnly? CollectedDate,
    string? Note,
    string? CollectedBy,
    DateTimeOffset? CollectedAt,
    uint Version,
    IReadOnlyList<RevenueLineEventResponse> Events
)
{
    public static RevenueLineDetailResponse From(
        RevenueLineDetailView view,
        IReadOnlyList<RevenueLineEventView> events,
        DateOnly today
    )
    {
        var state = RevenueLineState.Of(view.Status, view.Period, today);
        return new RevenueLineDetailResponse(
            view.Id,
            view.JobNumber,
            view.CustomerTitle,
            view.QuoteId,
            view.QuoteNumber,
            view.WonDate,
            view.Period.ToString(),
            CollectionCodes.Amount(view.Amount),
            state.Status,
            state.OverdueDays,
            view.CollectedDate,
            view.Note,
            view.CollectedByName,
            view.CollectedAt,
            view.Version,
            [.. events.Select(e => RevenueLineEventResponse.From(e, view.Id))]
        );
    }
}

/// <summary>Satır olayının panelde okunan yönü.</summary>
public enum RevenueLineEventKind
{
    /// <summary>Tahsil edildi.</summary>
    Collected = 1,

    /// <summary>Bu satır bölündü (kalan yeni satıra geçti).</summary>
    Split,

    /// <summary>Bu satır bölünerek oluştu (aynı bölme olayı, yeni satırın açısından).</summary>
    SplitCreated,
}

/// <summary>
/// Geçmiş satırı: tahsilatta tahsil edilen tutar, dönem, tarih, kısmi ve geçmiş ay işareti; bölmede (iki
/// yönde de) kalan tutar ve dönem.
/// </summary>
public sealed record RevenueLineEventResponse(
    RevenueLineEventKind Kind,
    DateTimeOffset OccurredAt,
    string UserName,
    string? Amount,
    string? Period,
    DateOnly? Date,
    bool? Partial,
    bool? PastMonthCorrection
)
{
    public static RevenueLineEventResponse From(RevenueLineEventView view, Guid lineId) =>
        view.Type switch
        {
            EventLogType.Collected => new(
                RevenueLineEventKind.Collected,
                view.OccurredAt,
                view.UserName,
                view.Amount is { } amount ? CollectionCodes.Amount(amount) : null,
                view.Period?.ToString(),
                view.Date,
                view.RemainingAmount is not null,
                view.PastMonthCorrection ?? false
            ),
            EventLogType.LineSplit => new(
                view.EntityId == lineId
                    ? RevenueLineEventKind.Split
                    : RevenueLineEventKind.SplitCreated,
                view.OccurredAt,
                view.UserName,
                view.RemainingAmount is { } remaining ? CollectionCodes.Amount(remaining) : null,
                view.Period?.ToString(),
                null,
                null,
                null
            ),
            _ => throw new InvalidOperationException("Bilinmeyen satır olayı."),
        };
}
