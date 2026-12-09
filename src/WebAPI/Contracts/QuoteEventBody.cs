using System.Text.Json.Serialization;
using CompanyScorecard.Application.Features.Quotes.Queries.GetQuoteHistory;
using CompanyScorecard.Domain.EventLog;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>QuoteEvent</c>: olay kaydının görünen özeti (kod, tarih, kim, ne
/// zaman); açıklama metni yok (spec 0007, Req 7).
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
                _ => throw new InvalidOperationException("Bilinmeyen olay türü."),
            },
            FromStatus = view.FromStatus is { } from ? QuoteBody.ToName(from) : default,
            ToStatus = QuoteBody.ToName(view.ToStatus),
            Date = view.Date,
            LossReason = view.LossReason is { } reason ? QuoteBody.ToName(reason) : default,
            OccurredAt = view.OccurredAt,
            UserName = view.UserName,
            Revision = view.Revision,
        };
}

/// <summary>
/// Olay türünün dış adı (<c>created</c> · <c>sent</c> · <c>lost</c> · <c>abandoned</c> ·
/// <c>revision_opened</c> · <c>revision_sent</c>).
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
}
