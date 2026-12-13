using System.Text.Json.Serialization;
using CompanyScorecard.Application.Features.Quotes.Queries.GetQuoteCustomerDecisions;
using CompanyScorecard.Application.Features.Quotes.ShareLinks;
using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>SharedQuoteDecisionRequest</c> (spec 0030 Req 2): bağlantı gövdede; karar
/// <c>approve</c> ya da <c>reject</c>. Kurum, teklif ve sürüm kimliği alınmaz (Req 9).
/// </summary>
public sealed class SharedQuoteDecisionRequest
{
    public string? Token { get; init; }

    /// <summary><c>approve</c> · <c>reject</c>; başka bir değer doğrulama hatasıdır.</summary>
    public string? Decision { get; init; }

    public string? Name { get; init; }

    /// <summary>Yalnız redde, isteğe bağlı.</summary>
    public string? Reason { get; init; }

    /// <summary>"Teklifi okudum" kutusu.</summary>
    public bool Confirmed { get; init; }

    public CustomerDecisionKind? ToKind() =>
        Decision switch
        {
            "approve" => CustomerDecisionKind.Approved,
            "reject" => CustomerDecisionKind.Rejected,
            _ => null,
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>SharedQuoteDecisionResult</c>: sonuç ve sayfanın güncel hali.</summary>
public sealed class SharedQuoteDecisionResultBody
{
    public required SharedQuoteDecisionOutcomeName Outcome { get; init; }

    public required SharedQuoteBody Page { get; init; }

    public static SharedQuoteDecisionResultBody From(SharedQuoteDecisionResult result) =>
        new()
        {
            Outcome = result.Outcome switch
            {
                SharedQuoteDecisionOutcome.Recorded => SharedQuoteDecisionOutcomeName.Recorded,
                SharedQuoteDecisionOutcome.AlreadyDecided =>
                    SharedQuoteDecisionOutcomeName.AlreadyDecided,
                SharedQuoteDecisionOutcome.NotOpen => SharedQuoteDecisionOutcomeName.NotOpen,
                _ => throw new InvalidOperationException("Bilinmeyen karar sonucu."),
            },
            Page = SharedQuoteBody.From(result.Page),
        };
}

/// <summary>Kararın sonucu: <c>recorded</c> · <c>already_decided</c> · <c>not_open</c>.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SharedQuoteDecisionOutcomeName>))]
public enum SharedQuoteDecisionOutcomeName
{
    [JsonStringEnumMemberName("recorded")]
    Recorded = 1,

    [JsonStringEnumMemberName("already_decided")]
    AlreadyDecided,

    [JsonStringEnumMemberName("not_open")]
    NotOpen,
}

/// <summary><c>contracts/openapi.json</c> → <c>SharedQuoteDecision</c> (spec 0030 Req 4): bağlı sürümün kararı.</summary>
public sealed class SharedQuoteDecisionBody
{
    public required CustomerDecisionKindName Kind { get; init; }

    public required DateTimeOffset DecidedAt { get; init; }

    public required string Name { get; init; }

    public required string Revision { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Reason { get; init; }

    public static SharedQuoteDecisionBody From(SharedQuoteDecision decision) =>
        new()
        {
            Kind = ToName(decision.Kind),
            DecidedAt = decision.DecidedAt,
            Name = decision.Name,
            Revision = decision.Revision,
            Reason = decision.Reason,
        };

    public static CustomerDecisionKindName ToName(CustomerDecisionKind kind) =>
        kind switch
        {
            CustomerDecisionKind.Approved => CustomerDecisionKindName.Approved,
            CustomerDecisionKind.Rejected => CustomerDecisionKindName.Rejected,
            _ => throw new InvalidOperationException("Bilinmeyen karar türü."),
        };
}

/// <summary>Müşteri kararı türünün dış adı (<c>approved</c> · <c>rejected</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CustomerDecisionKindName>))]
public enum CustomerDecisionKindName
{
    [JsonStringEnumMemberName("approved")]
    Approved = 1,

    [JsonStringEnumMemberName("rejected")]
    Rejected,
}

/// <summary>
/// <c>contracts/openapi.json</c> → <c>QuoteCustomerDecisions</c> (spec 0030 Req 6; plan A-4): kararlar ve bekleyen
/// sürüm (yoksa yazılmaz).
/// </summary>
public sealed class QuoteCustomerDecisionsBody
{
    public required IReadOnlyList<CustomerDecisionBody> Decisions { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WaitingRevision { get; init; }

    public static QuoteCustomerDecisionsBody From(QuoteCustomerDecisionsResponse response) =>
        new()
        {
            Decisions =
            [
                .. response.Decisions.Select(d => new CustomerDecisionBody
                {
                    Kind = SharedQuoteDecisionBody.ToName(d.Kind),
                    Revision = d.Revision,
                    Name = d.Name,
                    Reason = d.Reason,
                    DecidedAt = d.DecidedAt,
                }),
            ],
            WaitingRevision = response.WaitingRevision,
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>CustomerDecision</c>: tür, sürüm, ad soyad, gerekçe, zaman.</summary>
public sealed class CustomerDecisionBody
{
    public required CustomerDecisionKindName Kind { get; init; }

    public required string Revision { get; init; }

    public required string Name { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Reason { get; init; }

    public required DateTimeOffset DecidedAt { get; init; }
}
