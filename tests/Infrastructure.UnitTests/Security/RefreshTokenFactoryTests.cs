using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using CompanyScorecard.Infrastructure.Security;

namespace CompanyScorecard.Infrastructure.UnitTests.Security;

/// <summary>Spec 0039 Req 1 (ADR-0014): yenileme token'ı 256 bit rastgele, base64url; yalnız SHA-256 özeti saklanır.</summary>
public sealed class RefreshTokenFactoryTests
{
    private readonly RefreshTokenFactory _factory = new();

    [Fact]
    public void Create_256BitBase64Url_HashIsSha256Hex()
    {
        var token = _factory.Create();

        Base64Url.DecodeFromChars(token.Value).Length.ShouldBe(32);
        token.Value.ShouldNotContain("=");
        token.Value.ShouldNotContain("+");
        token.Value.ShouldNotContain("/");
        token.Hash.ShouldBe(
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token.Value)))
        );
        token.Hash.Length.ShouldBe(64);
        _factory.Hash(token.Value).ShouldBe(token.Hash);
    }

    [Fact]
    public void Create_EveryCallNewToken_ToStringHidesValue()
    {
        var tokens = Enumerable.Range(0, 100).Select(_ => _factory.Create()).ToList();

        tokens.Select(t => t.Value).Distinct(StringComparer.Ordinal).Count().ShouldBe(100);
        tokens[0].ToString().ShouldNotContain(tokens[0].Value);
        tokens[0].ToString().ShouldNotContain(tokens[0].Hash);
    }
}
