using System.ComponentModel.DataAnnotations;

namespace CompanyScorecard.Infrastructure.Security;

/// <summary>
/// JWT ayarları. <see cref="SigningKey"/> repoda değil: user-secrets (<c>Jwt:SigningKey</c>) ya da
/// ortam değişkeni (<c>Jwt__SigningKey</c>).
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public const int MinimumSigningKeyLength = 32;

    [Required]
    public string Issuer { get; set; } = string.Empty;

    [Required]
    public string Audience { get; set; } = string.Empty;

    [Required]
    [MinLength(MinimumSigningKeyLength)]
    public string SigningKey { get; set; } = string.Empty;

    [Range(1, 60)]
    public int AccessTokenMinutes { get; set; } = 15;
}
