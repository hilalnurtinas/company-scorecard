using System.ComponentModel.DataAnnotations;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>CreateCustomerRequest</c>. Boş/yalnız boşluk unvan model
/// bağlamada değil, doğrulayıcıda alan mesajıyla reddedilir (<c>AllowEmptyStrings</c>).
/// </summary>
public sealed class CreateCustomerRequest
{
    [Required(AllowEmptyStrings = true)]
    public required string Title { get; init; }

    public string? ContactName { get; init; }

    public string? Email { get; init; }

    public string? Phone { get; init; }

    public IReadOnlyList<string>? Tags { get; init; }
}
