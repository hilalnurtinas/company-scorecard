using System.Buffers.Binary;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using CompanyScorecard.Application.Common.Notifications;
using CompanyScorecard.Infrastructure.Notifications;
using Microsoft.Extensions.Options;

namespace CompanyScorecard.Infrastructure.Security;

/// <summary>
/// Haftalık özet kapatma bağlantısı (spec 0038 Req 11, plan R7): saklanmayan, HMAC-SHA256 ile imzalı token. İçerik:
/// sürüm (1 bayt), kurum (16), kullanıcı (16), verilme zamanı (Unix saniye, 8) ve 32 baytlık imza; base64url.
/// İmza sabit zamanlı karşılaştırılır; bozuk, değiştirilmiş, başka anahtarla imzalanmış ya da 30 günden eski token
/// geçersizdir (hangisi olduğu söylenmez). Anahtar <c>WeeklySummary__TokenKey</c>.
/// </summary>
public sealed class HmacUnsubscribeTokens(IOptions<WeeklySummaryOptions> options)
    : IUnsubscribeTokens
{
    private const byte Version = 1;
    private const int PayloadLength = 1 + 16 + 16 + 8;
    private const int SignatureLength = 32;
    private const int TokenLength = PayloadLength + SignatureLength;

    private readonly byte[] _key = Encoding.UTF8.GetBytes(options.Value.TokenKey);

    public string Create(Guid organizationId, Guid userId, DateTimeOffset issuedAt)
    {
        var token = new byte[TokenLength];
        token[0] = Version;
        organizationId.TryWriteBytes(token.AsSpan(1, 16), bigEndian: true, out _);
        userId.TryWriteBytes(token.AsSpan(17, 16), bigEndian: true, out _);
        BinaryPrimitives.WriteInt64BigEndian(token.AsSpan(33, 8), issuedAt.ToUnixTimeSeconds());
        HMACSHA256.HashData(_key, token.AsSpan(0, PayloadLength), token.AsSpan(PayloadLength));
        return Base64Url.EncodeToString(token);
    }

    public UnsubscribeTokenClaims? Validate(string token, DateTimeOffset now)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 2 * TokenLength)
        {
            return null;
        }

        var bytes = new byte[TokenLength];
        if (
            !Base64Url.IsValid(token, out var decodedLength)
            || decodedLength != TokenLength
            || Base64Url.DecodeFromChars(token, bytes) != TokenLength
        )
        {
            return null;
        }

        Span<byte> expected = stackalloc byte[SignatureLength];
        HMACSHA256.HashData(_key, bytes.AsSpan(0, PayloadLength), expected);
        if (
            !CryptographicOperations.FixedTimeEquals(expected, bytes.AsSpan(PayloadLength))
            || bytes[0] != Version
        )
        {
            return null;
        }

        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(
            BinaryPrimitives.ReadInt64BigEndian(bytes.AsSpan(33, 8))
        );
        if (now >= issuedAt + IUnsubscribeTokens.Lifetime)
        {
            return null;
        }

        return new UnsubscribeTokenClaims(
            new Guid(bytes.AsSpan(1, 16), bigEndian: true),
            new Guid(bytes.AsSpan(17, 16), bigEndian: true),
            issuedAt
        );
    }
}
