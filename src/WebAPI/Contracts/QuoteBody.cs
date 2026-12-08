using System.Text.Json.Serialization;
using CompanyScorecard.Application.Features.Quotes;
using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>Quote</c>. <see cref="Amount"/> değişmez kültürde tam tutar
/// (<c>1250000.50</c>), <see cref="AmountWhole"/> kuruşsuz (<c>1250001</c>); önyüz yalnız biçimlendirir.
/// Geçiş alanları spec 0007'dendir; <see cref="AgeDays"/> yalnız açık tekliflerde.
/// </summary>
public sealed class QuoteBody
{
    public required Guid Id { get; init; }

    /// <summary>TKF-YYYY-NNN</summary>
    public required string Number { get; init; }

    /// <summary>R0</summary>
    public required string Revision { get; init; }

    public required QuoteStatusName Status { get; init; }

    public required Guid CustomerId { get; init; }

    public required string CustomerTitle { get; init; }

    public required string Subject { get; init; }

    public required string Amount { get; init; }

    public required string AmountWhole { get; init; }

    public required DateOnly QuoteDate { get; init; }

    public DateOnly? ValidUntil { get; init; }

    public required Guid AssigneeId { get; init; }

    public required string AssigneeName { get; init; }

    public string? Note { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }

    /// <summary>İyimser kilit sürümü; düzenlemede ve geçişte geri gönderilir.</summary>
    public required uint Version { get; init; }

    public DateOnly? SentDate { get; init; }

    public DateOnly? ClosedDate { get; init; }

    /// <summary>
    /// Yalnız KAYBEDİLDİ'de. Boş enum (0) yazılmaz: <c>Nullable&lt;enum&gt;</c> üretilen OpenAPI'de
    /// <c>oneOf</c> olur ve sözleşmedeki <c>type: string, enum</c> karşılanmaz.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public LossReasonName LossReason { get; init; }

    public string? ClosingNote { get; init; }

    /// <summary>Açık tekliflerde gönderimden bugüne gün; diğerlerinde yok.</summary>
    public int? AgeDays { get; init; }

    public static QuoteBody From(QuoteResponse quote) =>
        new()
        {
            Id = quote.Id,
            Number = quote.Number,
            Revision = quote.CurrentRevision,
            Status = ToName(quote.Status),
            CustomerId = quote.CustomerId,
            CustomerTitle = quote.CustomerTitle,
            Subject = quote.Subject,
            Amount = quote.Amount,
            AmountWhole = quote.AmountWhole,
            QuoteDate = quote.QuoteDate,
            ValidUntil = quote.ValidUntil,
            AssigneeId = quote.AssigneeId,
            AssigneeName = quote.AssigneeName,
            Note = quote.Note,
            UpdatedAt = quote.UpdatedAt,
            Version = quote.Version,
            SentDate = quote.SentDate,
            ClosedDate = quote.ClosedDate,
            LossReason = quote.LossReason is { } reason ? ToName(reason) : default,
            ClosingNote = quote.ClosingNote,
            AgeDays = quote.AgeDays,
        };

    public static QuoteStatusName ToName(QuoteStatus status) =>
        status switch
        {
            QuoteStatus.Draft => QuoteStatusName.Draft,
            QuoteStatus.Sent => QuoteStatusName.Sent,
            QuoteStatus.Lost => QuoteStatusName.Lost,
            QuoteStatus.Abandoned => QuoteStatusName.Abandoned,
            _ => throw new InvalidOperationException("Bilinmeyen teklif durumu."),
        };

    public static LossReasonName ToName(LossReason reason) =>
        reason switch
        {
            Domain.Quotes.LossReason.Price => LossReasonName.Price,
            Domain.Quotes.LossReason.Competitor => LossReasonName.Competitor,
            Domain.Quotes.LossReason.Timing => LossReasonName.Timing,
            Domain.Quotes.LossReason.Other => LossReasonName.Other,
            _ => throw new InvalidOperationException("Bilinmeyen kayıp nedeni."),
        };
}

/// <summary>
/// Teklif durumunun dış adı; JSON'da küçük harfli dize (<c>draft</c>). 1'den başlar: 0 "yok" demektir ve
/// isteğe bağlı alanlarda yazılmaz.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<QuoteStatusName>))]
public enum QuoteStatusName
{
    [JsonStringEnumMemberName("draft")]
    Draft = 1,

    [JsonStringEnumMemberName("sent")]
    Sent,

    [JsonStringEnumMemberName("lost")]
    Lost,

    [JsonStringEnumMemberName("abandoned")]
    Abandoned,
}

/// <summary>
/// Kayıp nedeninin dış adı (<c>price</c> · <c>competitor</c> · <c>timing</c> · <c>other</c>). 1'den
/// başlar: 0 "yok" demektir ve yazılmaz.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<LossReasonName>))]
public enum LossReasonName
{
    [JsonStringEnumMemberName("price")]
    Price = 1,

    [JsonStringEnumMemberName("competitor")]
    Competitor,

    [JsonStringEnumMemberName("timing")]
    Timing,

    [JsonStringEnumMemberName("other")]
    Other,
}
