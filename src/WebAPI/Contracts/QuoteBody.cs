using System.Text.Json.Serialization;
using CompanyScorecard.Application.Features.Quotes;
using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>Quote</c>. <see cref="Amount"/> değişmez kültürde tam tutar
/// (<c>1250000.50</c>), <see cref="AmountWhole"/> kuruşsuz (<c>1250001</c>); önyüz yalnız biçimlendirir.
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

    /// <summary>İyimser kilit sürümü; düzenlemede geri gönderilir.</summary>
    public required uint Version { get; init; }

    public static QuoteBody From(QuoteResponse quote) =>
        new()
        {
            Id = quote.Id,
            Number = quote.Number,
            Revision = quote.Revision,
            Status = quote.Status switch
            {
                QuoteStatus.Draft => QuoteStatusName.Draft,
                _ => throw new InvalidOperationException("Bilinmeyen teklif durumu."),
            },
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
        };
}

/// <summary>Teklif durumunun dış adı; JSON'da küçük harfli dize (<c>draft</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<QuoteStatusName>))]
public enum QuoteStatusName
{
    [JsonStringEnumMemberName("draft")]
    Draft,
}
