using System.Text.Json.Serialization;
using CompanyScorecard.Application.Features.Quotes;
using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>Quote</c>. <see cref="Amount"/> değişmez kültürde tam tutar
/// (<c>1250000.50</c>), <see cref="AmountWhole"/> kuruşsuz (<c>1250001</c>); önyüz yalnız biçimlendirir.
/// Geçiş alanları spec 0007'dendir; <see cref="AgeDays"/> yalnız açık tekliflerde. Spec 0008: konu,
/// tutar, geçerlilik, not ve gönderim tarihi geçerli (son gönderilmiş) sürümdendir; REVİZYONDA'da taslak
/// sürüm <see cref="DraftRevision"/>'dadır. Spec 0011: kazanılmış teklifte <see cref="JobNumber"/>.
/// </summary>
public sealed class QuoteBody
{
    public required Guid Id { get; init; }

    /// <summary>TKF-YYYY-NNN</summary>
    public required string Number { get; init; }

    /// <summary>Görünen sürüm (R0); geçerli sürümle aynı (spec 0008 R-10 kararı, plan A-4).</summary>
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

    /// <summary>Açık tekliflerde ilk gönderimden bugüne gün; diğerlerinde yok.</summary>
    public int? AgeDays { get; init; }

    /// <summary>Geçerli (son gönderilmiş) sürüm; TASLAK'ta R0.</summary>
    public required string CurrentRevision { get; init; }

    /// <summary>
    /// REVİZYONDA'daki taslak sürüm; diğer durumlarda <c>null</c> ve yazılmaz. Tip bilerek null olamaz
    /// bildirilir: null olabilir başvuru üretilen OpenAPI'de <c>oneOf[null, $ref]</c> olur ve sözleşmedeki
    /// <c>$ref</c>'i karşılamaz (Known traps, <c>Nullable&lt;enum&gt;</c> ile aynı tuzak).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DraftRevisionBody DraftRevision { get; init; } = null!;

    /// <summary>Kazanılmış teklifte işin numarası (İŞ-001); diğerlerinde yazılmaz.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? JobNumber { get; init; }

    /// <summary>
    /// Spec 0030: GÖNDERİLDİ teklifte geçerli sürümün müşteri kararı (yalnız tür); yoksa yazılmaz (boş enum 0, bkz.
    /// <see cref="LossReason"/>).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public CustomerDecisionKindName CustomerDecision { get; init; }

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
            CurrentRevision = quote.CurrentRevision,
            DraftRevision = quote.DraftRevision is { } draft
                ? new DraftRevisionBody
                {
                    Revision = draft.Revision,
                    Amount = draft.Amount,
                    AmountWhole = draft.AmountWhole,
                }
                : null!,
            JobNumber = quote.JobNumber,
            CustomerDecision = quote.CustomerDecision is { } decision
                ? SharedQuoteDecisionBody.ToName(decision)
                : default,
        };

    public static QuoteStatusName ToName(QuoteStatus status) =>
        status switch
        {
            QuoteStatus.Draft => QuoteStatusName.Draft,
            QuoteStatus.Sent => QuoteStatusName.Sent,
            QuoteStatus.Revised => QuoteStatusName.Revised,
            QuoteStatus.Lost => QuoteStatusName.Lost,
            QuoteStatus.Abandoned => QuoteStatusName.Abandoned,
            QuoteStatus.Won => QuoteStatusName.Won,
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

    [JsonStringEnumMemberName("revised")]
    Revised,

    [JsonStringEnumMemberName("won")]
    Won,
}

/// <summary><c>contracts/openapi.json</c> → <c>DraftRevision</c>: REVİZYONDA'daki taslak sürüm.</summary>
public sealed class DraftRevisionBody
{
    /// <summary>R2</summary>
    public required string Revision { get; init; }

    public required string Amount { get; init; }

    public required string AmountWhole { get; init; }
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
