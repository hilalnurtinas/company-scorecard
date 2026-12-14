using System.Text.Json.Serialization;
using CompanyScorecard.Application.Features.Collections;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>RevenueLineEvent</c> (spec 0012 Req 5, 12): tahsilatta tahsil edilen
/// tutar, dönem, tarih, kısmi ve geçmiş ay işareti; bölmede (<c>split</c> bu satır bölündü,
/// <c>split_created</c> bu satır bölünerek oluştu — aynı olay) kalan tutar ve dönem; geri almada
/// (<c>collection_reversed</c>, spec 0013) geri alınan tutar, dönem, tahsilat tarihi, geçmiş ay işareti ve
/// gerekçe (geri alma kaydından).
/// </summary>
public sealed class RevenueLineEventBody
{
    public required RevenueLineEventTypeName Type { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }

    public required string UserName { get; init; }

    public string? Amount { get; init; }

    /// <summary>YYYY-AA</summary>
    public string? Period { get; init; }

    public DateOnly? Date { get; init; }

    public bool? Partial { get; init; }

    public bool? PastMonthCorrection { get; init; }

    /// <summary>Yalnız collection_reversed: geri alma gerekçesi.</summary>
    public string? Reason { get; init; }

    /// <summary>Yalnız job_completed ve job_cancelled: işin numarası (spec 0031).</summary>
    public string? JobNumber { get; init; }

    public static RevenueLineEventBody From(RevenueLineEventResponse view) =>
        new()
        {
            Type = view.Kind switch
            {
                RevenueLineEventKind.Collected => RevenueLineEventTypeName.Collected,
                RevenueLineEventKind.Split => RevenueLineEventTypeName.Split,
                RevenueLineEventKind.SplitCreated => RevenueLineEventTypeName.SplitCreated,
                RevenueLineEventKind.CollectionReversed =>
                    RevenueLineEventTypeName.CollectionReversed,
                RevenueLineEventKind.JobCompleted => RevenueLineEventTypeName.JobCompleted,
                RevenueLineEventKind.JobCancelled => RevenueLineEventTypeName.JobCancelled,
                _ => throw new InvalidOperationException("Bilinmeyen satır olayı."),
            },
            OccurredAt = view.OccurredAt,
            UserName = view.UserName,
            Amount = view.Amount,
            Period = view.Period,
            Date = view.Date,
            Partial = view.Partial,
            PastMonthCorrection = view.PastMonthCorrection,
            Reason = view.Reason,
            JobNumber = view.JobNumber,
        };
}

/// <summary>
/// Satır olayının dış adı (<c>collected</c> · <c>split</c> · <c>split_created</c> ·
/// <c>collection_reversed</c>).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<RevenueLineEventTypeName>))]
public enum RevenueLineEventTypeName
{
    [JsonStringEnumMemberName("collected")]
    Collected = 1,

    [JsonStringEnumMemberName("split")]
    Split,

    [JsonStringEnumMemberName("split_created")]
    SplitCreated,

    [JsonStringEnumMemberName("collection_reversed")]
    CollectionReversed,

    /// <summary>Satırın işi tamamlandı (spec 0031).</summary>
    [JsonStringEnumMemberName("job_completed")]
    JobCompleted,

    /// <summary>Satırın işi iptal edildi (spec 0031).</summary>
    [JsonStringEnumMemberName("job_cancelled")]
    JobCancelled,
}
