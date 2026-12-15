using System.Text.Json.Serialization;
using CompanyScorecard.Application.Features.Quotes.Queries.GetQuoteHistory;
using CompanyScorecard.Domain.EventLog;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>QuoteEvent</c>: olay kaydının görünen özeti (kod, tarih, kim, ne
/// zaman); açıklama metni yok (spec 0007, Req 7). Kazanma olayında iş numarası, şablon ve taksit sayısı
/// (spec 0011 Req 12).
/// </summary>
public sealed class QuoteEventBody
{
    public required QuoteEventTypeName Type { get; init; }

    /// <summary>Oluşturmada yok (0 yazılmaz; bkz. <see cref="QuoteBody.LossReason"/>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public QuoteStatusName FromStatus { get; init; }

    public QuoteStatusName ToStatus { get; init; }

    public DateOnly? Date { get; init; }

    /// <summary>Yalnız kayıp olayında.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public LossReasonName LossReason { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }

    public required string UserName { get; init; }

    /// <summary>Revizyon olaylarında sürüm (R2); diğerlerinde yazılmaz.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Revision { get; init; }

    /// <summary>Kazanma olayında açılan işin, iş olaylarında kapanan işin numarası; diğerlerinde yazılmaz.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? JobNumber { get; init; }

    /// <summary>Kazanma olayında dağıtım şablonu (0 yazılmaz; bkz. <see cref="QuoteBody.LossReason"/>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public AllocationTemplateName Template { get; init; }

    /// <summary>Kazanma olayında taksit sayısı (tek seferlikte 1); diğerlerinde yazılmaz.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Installments { get; init; }

    /// <summary>Sonlandırma olayında son ay, YYYY-AA (spec 0034); diğerlerinde yazılmaz.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? EndPeriod { get; init; }

    public static QuoteEventBody From(QuoteEventResponse view) =>
        new()
        {
            Type = view.Type switch
            {
                EventLogType.Created => QuoteEventTypeName.Created,
                EventLogType.Sent => QuoteEventTypeName.Sent,
                EventLogType.Lost => QuoteEventTypeName.Lost,
                EventLogType.Abandoned => QuoteEventTypeName.Abandoned,
                EventLogType.RevisionOpened => QuoteEventTypeName.RevisionOpened,
                EventLogType.RevisionSent => QuoteEventTypeName.RevisionSent,
                EventLogType.Won => QuoteEventTypeName.Won,
                EventLogType.CustomerApproved => QuoteEventTypeName.CustomerApproved,
                EventLogType.CustomerRejected => QuoteEventTypeName.CustomerRejected,
                EventLogType.JobCompleted => QuoteEventTypeName.JobCompleted,
                EventLogType.JobCancelled => QuoteEventTypeName.JobCancelled,
                EventLogType.JobEnded => QuoteEventTypeName.JobEnded,
                _ => throw new InvalidOperationException("Bilinmeyen olay türü."),
            },
            FromStatus = view.FromStatus is { } from ? QuoteBody.ToName(from) : default,
            ToStatus = QuoteBody.ToName(view.ToStatus),
            Date = view.Date,
            LossReason = view.LossReason is { } reason ? QuoteBody.ToName(reason) : default,
            OccurredAt = view.OccurredAt,
            UserName = view.UserName,
            Revision = view.Revision,
            JobNumber = view.JobNumber,
            Template = view.Template is { } template ? JobBody.ToName(template) : default,
            Installments = view.Installments,
            EndPeriod = view.EndPeriod,
        };
}

/// <summary>
/// Olay türünün dış adı (<c>created</c> · <c>sent</c> · <c>lost</c> · <c>abandoned</c> ·
/// <c>revision_opened</c> · <c>revision_sent</c> · <c>won</c>).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<QuoteEventTypeName>))]
public enum QuoteEventTypeName
{
    [JsonStringEnumMemberName("created")]
    Created = 1,

    [JsonStringEnumMemberName("sent")]
    Sent,

    [JsonStringEnumMemberName("lost")]
    Lost,

    [JsonStringEnumMemberName("abandoned")]
    Abandoned,

    [JsonStringEnumMemberName("revision_opened")]
    RevisionOpened,

    [JsonStringEnumMemberName("revision_sent")]
    RevisionSent,

    [JsonStringEnumMemberName("won")]
    Won,

    /// <summary>Müşteri bağlantıdan onayladı (spec 0030); aktör "Müşteri bağlantısı".</summary>
    [JsonStringEnumMemberName("customer_approved")]
    CustomerApproved,

    /// <summary>Müşteri bağlantıdan reddetti (spec 0030); aktör "Müşteri bağlantısı".</summary>
    [JsonStringEnumMemberName("customer_rejected")]
    CustomerRejected,

    /// <summary>Teklifin işi tamamlandı (spec 0031); teklif KAZANILDI kalır.</summary>
    [JsonStringEnumMemberName("job_completed")]
    JobCompleted,

    /// <summary>Teklifin işi iptal edildi (spec 0031); gerekçe yok, teklif KAZANILDI kalır.</summary>
    [JsonStringEnumMemberName("job_cancelled")]
    JobCancelled,

    /// <summary>Teklifin süresiz işi sonlandırıldı (spec 0034); son ayla, iş AKTİF kalır.</summary>
    [JsonStringEnumMemberName("job_ended")]
    JobEnded,
}
