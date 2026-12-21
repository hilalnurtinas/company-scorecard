using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using CompanyScorecard.Application.Common.Security;

namespace CompanyScorecard.Infrastructure.Security;

/// <summary>Yenileme token'ı (ADR-0014): 32 bayt rastgele, base64url (dolgusuz); SHA-256 özet, küçük harf hex.</summary>
public sealed class RefreshTokenFactory : IRefreshTokenFactory
{
    public const int TokenBytes = 32;

    public RefreshToken Create()
    {
        var value = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
        return new RefreshToken(value, Hash(value));
    }

    public string Hash(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }
}
