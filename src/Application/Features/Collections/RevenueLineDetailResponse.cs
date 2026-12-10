using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;

namespace CompanyScorecard.Application.Features.Collections;

/// <summary>
/// Satır paneli (spec 0012 Req 5): tutarlar değişmez kültürde tam tutar (<c>416666.83</c>), dönem
/// <c>YYYY-AA</c>; durum ve gecikme günü kurumun bugününe göre hesaplanır (<see cref="RevenueLineState"/>);
/// tahsil edilmiş satırda tarih, not, kaydedenin adı ve kayıt zamanı; geçmiş eskiden yeniye. Spec 0013:
/// tahsil edilmiş satırda geri almanın etkisi (<see cref="ReversalPreview"/>; önyüz hesaplamaz — yasak 7).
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
    IReadOnlyList<RevenueLineEventResponse> Events,
    ReversalPreviewResponse? ReversalPreview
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
            [.. events.Select(e => RevenueLineEventResponse.From(e, view.Id))],
            ReversalPreviewResponse.Of(view, events, today)
        );
    }
}

/// <summary>
/// Geri almanın etkisi (spec 0013 Req 2, plan R8), yalnız TAHSİL EDİLDİ satırda; sunucu hesaplar:
/// gerçekleşmesi düşecek ay tahsilat tarihinin ayıdır (BR-9), geçmiş ay işareti bu ayın tahsilat tarihinin
/// ayından sonra olmasıdır (BR-12); geri alındıktan sonra satır GECİKTİ olacaksa gecikme günü
/// (<see cref="RevenueLineState"/>, satırın dönemine göre); satır kısmi tahsilatla bölündüyse son bölmede
/// ayrılan satırın **bugünkü** tutarı (o satır sonradan tahsil edilip bölünmüş olabilir; review round 1 F-1).
/// </summary>
public sealed record ReversalPreviewResponse(
    string ActualMonth,
    bool PastMonth,
    int? OverdueDaysAfter,
    string? SplitRemainderAmount
)
{
    public static ReversalPreviewResponse? Of(
        RevenueLineDetailView view,
        IReadOnlyList<RevenueLineEventView> events,
        DateOnly today
    )
    {
        if (view.Status != RevenueLineStatus.Collected || view.CollectedDate is not { } date)
        {
            return null;
        }

        var actualMonth = Period.FromDate(date);
        var split = events.LastOrDefault(e =>
            e.Type == EventLogType.LineSplit && e.EntityId == view.Id
        );
        return new ReversalPreviewResponse(
            actualMonth.ToString(),
            actualMonth < Period.FromDate(today),
            RevenueLineState.Of(RevenueLineStatus.Pending, view.Period, today).OverdueDays,
            (split?.RelatedLineAmount ?? split?.RemainingAmount) is { } remaining
                ? CollectionCodes.Amount(remaining)
                : null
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

    /// <summary>Tahsilat gerekçeyle geri alındı (spec 0013).</summary>
    CollectionReversed,
}

/// <summary>
/// Geçmiş satırı: tahsilatta tahsil edilen tutar, dönem, tarih, kısmi ve geçmiş ay işareti; bölmede (iki
/// yönde de) kalan tutar ve dönem; geri almada geri alınan tutar, dönem, tahsilat tarihi, geçmiş ay işareti
/// ve gerekçe (geri alma kaydından; spec 0013 Req 8).
/// </summary>
public sealed record RevenueLineEventResponse(
    RevenueLineEventKind Kind,
    DateTimeOffset OccurredAt,
    string UserName,
    string? Amount,
    string? Period,
    DateOnly? Date,
    bool? Partial,
    bool? PastMonthCorrection,
    string? Reason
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
                view.PastMonthCorrection ?? false,
                null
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
                null,
                null
            ),
            EventLogType.CollectionReversed => new(
                RevenueLineEventKind.CollectionReversed,
                view.OccurredAt,
                view.UserName,
                view.Amount is { } reversed ? CollectionCodes.Amount(reversed) : null,
                view.Period?.ToString(),
                view.Date,
                null,
                view.PastMonthCorrection ?? false,
                view.Reason
            ),
            _ => throw new InvalidOperationException("Bilinmeyen satır olayı."),
        };
}
