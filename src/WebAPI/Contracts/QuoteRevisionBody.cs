using System.Text.Json.Serialization;
using CompanyScorecard.Application.Features.Quotes.Queries.GetQuoteRevisions;
using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>QuoteRevision</c>: sürümün salt okunur görünümü (spec 0008 Req 11).
/// Tutar değişmez kültürde tam ve kuruşsuz; durum <c>sent</c> · <c>draft</c> · <c>unsent</c>.
/// </summary>
public sealed class QuoteRevisionBody
{
    /// <summary>R0</summary>
    public required string Revision { get; init; }

    public required string Subject { get; init; }

    public required string Amount { get; init; }

    public required string AmountWhole { get; init; }

    public DateOnly? ValidUntil { get; init; }

    public string? Note { get; init; }

    public DateOnly? SentDate { get; init; }

    public required QuoteRevisionStateName State { get; init; }

    public static QuoteRevisionBody From(QuoteRevisionResponse revision) =>
        new()
        {
            Revision = revision.Revision,
            Subject = revision.Subject,
            Amount = revision.Amount,
            AmountWhole = revision.AmountWhole,
            ValidUntil = revision.ValidUntil,
            Note = revision.Note,
            SentDate = revision.SentDate,
            State = revision.State switch
            {
                QuoteRevisionState.Sent => QuoteRevisionStateName.Sent,
                QuoteRevisionState.Draft => QuoteRevisionStateName.Draft,
                QuoteRevisionState.Unsent => QuoteRevisionStateName.Unsent,
                _ => throw new InvalidOperationException("Bilinmeyen sürüm durumu."),
            },
        };
}

/// <summary>Sürüm durumunun dış adı (<c>sent</c> · <c>draft</c> · <c>unsent</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<QuoteRevisionStateName>))]
public enum QuoteRevisionStateName
{
    [JsonStringEnumMemberName("sent")]
    Sent = 1,

    [JsonStringEnumMemberName("draft")]
    Draft,

    [JsonStringEnumMemberName("unsent")]
    Unsent,
}
