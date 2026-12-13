using System.Text.Json.Serialization;
using CompanyScorecard.Application.Features.Quotes.ShareLinks;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>QuoteShareLinkCreated</c> (spec 0029 Req 2): bağlantı yalnız bu yanıtta, bir kez.
/// </summary>
public sealed class QuoteShareLinkCreatedBody
{
    public required string Token { get; init; }

    /// <summary>Bağlı sürüm: R1</summary>
    public required string Revision { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }

    public static QuoteShareLinkCreatedBody From(QuoteShareLinkCreated created) =>
        new()
        {
            Token = created.Token,
            Revision = created.Revision,
            CreatedAt = created.CreatedAt,
            ExpiresAt = created.ExpiresAt,
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>QuoteShareLinkStatus</c> (spec 0029 Req 3): bağlantının kendisi yok.</summary>
public sealed class QuoteShareLinkStatusBody
{
    public required string Revision { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }

    public required string CreatedByName { get; init; }

    public static QuoteShareLinkStatusBody From(QuoteShareLinkStatusResponse status) =>
        new()
        {
            Revision = status.Revision,
            CreatedAt = status.CreatedAt,
            ExpiresAt = status.ExpiresAt,
            CreatedByName = status.CreatedByName,
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>SharedQuoteRequest</c>: bağlantı gövdede (yol ve sorgu loglanır).</summary>
public sealed class SharedQuoteRequest
{
    public string? Token { get; init; }
}

/// <summary>
/// <c>contracts/openapi.json</c> → <c>SharedQuote</c> (spec 0029 Req 4, 6): durum ve kurum adı her zaman; teklif alanları
/// yalnız <c>open</c>'da dolu (güncellendi ve kapalıda yok). Tutar değişmez kültürde tam tutar; önyüz biçimlendirir.
/// </summary>
public sealed class SharedQuoteBody
{
    public required SharedQuoteStateName State { get; init; }

    public required string OrganizationName { get; init; }

    public string? Number { get; init; }

    public string? Revision { get; init; }

    public DateOnly? QuoteDate { get; init; }

    public DateOnly? ValidUntil { get; init; }

    public string? CustomerTitle { get; init; }

    public string? Subject { get; init; }

    public string? Amount { get; init; }

    public string? Note { get; init; }

    /// <summary>
    /// Bağlı sürümün müşteri kararı (spec 0030 Req 4); yoksa ya da teklif açık değilse yazılmaz. Tip bilerek null
    /// olamaz bildirilir (<see cref="QuoteBody.DraftRevision"/> ile aynı tuzak).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SharedQuoteDecisionBody Decision { get; init; } = null!;

    public static SharedQuoteBody From(SharedQuoteResponse response) =>
        new()
        {
            State = response.State switch
            {
                SharedQuoteState.Open => SharedQuoteStateName.Open,
                SharedQuoteState.Updated => SharedQuoteStateName.Updated,
                SharedQuoteState.Closed => SharedQuoteStateName.Closed,
                _ => throw new InvalidOperationException("Bilinmeyen müşteri sayfası durumu."),
            },
            OrganizationName = response.OrganizationName,
            Number = response.Content?.Number,
            Revision = response.Content?.Revision,
            QuoteDate = response.Content?.QuoteDate,
            ValidUntil = response.Content?.ValidUntil,
            CustomerTitle = response.Content?.CustomerTitle,
            Subject = response.Content?.Subject,
            Amount = response.Content?.Amount,
            Note = response.Content?.Note,
            Decision = response.Decision is { } decision
                ? SharedQuoteDecisionBody.From(decision)
                : null!,
        };
}

/// <summary>Müşteri sayfası durumunun dış adı (<c>open</c> · <c>updated</c> · <c>closed</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SharedQuoteStateName>))]
public enum SharedQuoteStateName
{
    [JsonStringEnumMemberName("open")]
    Open = 1,

    [JsonStringEnumMemberName("updated")]
    Updated,

    [JsonStringEnumMemberName("closed")]
    Closed,
}
