namespace CompanyScorecard.Application.Common.Security;

/// <summary>
/// Yenileme token'ı (spec 0039 Req 1, ADR-0014): 32 bayt (256 bit) rastgele, base64url; sunucu yalnız SHA-256 özetini
/// saklar. Token, özeti ve cookie değeri loglanmaz.
/// </summary>
public interface IRefreshTokenFactory
{
    /// <summary>Yeni token ve özeti.</summary>
    RefreshToken Create();

    /// <summary>Gelen token'ın özeti: SHA-256, küçük harf hex.</summary>
    string Hash(string token);
}

/// <summary>Yeni token ve özeti. Metne çevrilince değer yazılmaz (yanlışlıkla loglanmasın).</summary>
public sealed record RefreshToken(string Value, string Hash)
{
    public override string ToString() => "RefreshToken { *** }";
}
