namespace CompanyScorecard.Application.Features.Auth.Commands;

/// <summary>
/// Yanıtta cookie'ye yazılacak yenileme token'ı (spec 0039 Req 1): yalnız WebAPI'ye döner, gövdeye girmez.
/// <paramref name="ExpiresAt"/> cookie'nin ömrüdür (hareketsizlik ve mutlak sınırın erkeni). Metne çevrilince değer
/// yazılmaz (yanlışlıkla loglanmasın).
/// </summary>
public sealed record IssuedRefreshToken(string Value, DateTimeOffset ExpiresAt)
{
    public override string ToString() => "IssuedRefreshToken { *** }";
}

/// <summary>Giriş ya da yenileme sonucu: erişim token'ı gövdede, yenileme token'ı (varsa) cookie'de.</summary>
public sealed record SessionTokens(
    string AccessToken,
    DateTimeOffset ExpiresAt,
    IssuedRefreshToken? RefreshToken
)
{
    public override string ToString() => "SessionTokens { *** }";
}
