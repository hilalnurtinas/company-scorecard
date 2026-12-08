using System.ComponentModel.DataAnnotations;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>CreateQuoteRequest</c>. Tutar tr-TR dizesidir
/// (<c>1.250.000,50</c>; plan R3). Boş konu/tutar model bağlamada değil, doğrulayıcıda alan mesajıyla
/// reddedilir (<c>AllowEmptyStrings</c>).
/// </summary>
public sealed class CreateQuoteRequest
{
    public required Guid CustomerId { get; init; }

    [Required(AllowEmptyStrings = true)]
    public required string Subject { get; init; }

    [Required(AllowEmptyStrings = true)]
    public required string Amount { get; init; }

    /// <summary>Yoksa kurumun bugünü.</summary>
    public DateOnly? QuoteDate { get; init; }

    public DateOnly? ValidUntil { get; init; }

    /// <summary>Yoksa oluşturan kullanıcı.</summary>
    public Guid? AssigneeId { get; init; }

    public string? Note { get; init; }
}
