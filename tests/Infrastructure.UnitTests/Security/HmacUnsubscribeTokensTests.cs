using System.Buffers.Text;
using CompanyScorecard.Application.Common.Notifications;
using CompanyScorecard.Infrastructure.Notifications;
using CompanyScorecard.Infrastructure.Security;
using Microsoft.Extensions.Options;

namespace CompanyScorecard.Infrastructure.UnitTests.Security;

/// <summary>
/// Spec 0038 — AC-11 (Req 11, plan R7): kapatma bağlantısı saklanmaz, HMAC-SHA256 ile imzalıdır; kullanıcıya ve kuruma
/// özeldir, 30 gün geçerlidir; değiştirilmiş, başka anahtarla imzalanmış, bozuk ya da süresi dolmuş token geçersizdir.
/// </summary>
public sealed class HmacUnsubscribeTokensTests
{
    private static readonly DateTimeOffset IssuedAt = new(2026, 12, 21, 5, 0, 0, TimeSpan.Zero);

    private static readonly Guid Organization = Guid.Parse("0193f3c1-0000-7000-8000-000000000001");

    private static readonly Guid User = Guid.Parse("0193f3c1-0000-7000-8000-000000000002");

    [Fact]
    public void HmacUnsubscribeTokens_RoundTrip_ReturnsOrganizationAndUser()
    {
        var tokens = Tokens("k-" + new string('a', 40));

        var claims = tokens.Validate(tokens.Create(Organization, User, IssuedAt), IssuedAt);

        claims.ShouldNotBeNull();
        claims.OrganizationId.ShouldBe(Organization);
        claims.UserId.ShouldBe(User);
        claims.IssuedAt.ShouldBe(IssuedAt);
    }

    [Fact]
    public void HmacUnsubscribeTokens_ValidFor30Days()
    {
        var tokens = Tokens("k-" + new string('b', 40));
        var token = tokens.Create(Organization, User, IssuedAt);

        tokens.Validate(token, IssuedAt.AddDays(30).AddSeconds(-1)).ShouldNotBeNull();
        tokens.Validate(token, IssuedAt.AddDays(30)).ShouldBeNull();
        tokens.Validate(token, IssuedAt.AddDays(45)).ShouldBeNull();
    }

    [Fact]
    public void HmacUnsubscribeTokens_EveryTamperedByte_Rejected()
    {
        var tokens = Tokens("k-" + new string('c', 40));
        var bytes = Base64Url.DecodeFromChars(tokens.Create(Organization, User, IssuedAt));

        for (var i = 0; i < bytes.Length; i++)
        {
            var tampered = (byte[])bytes.Clone();
            tampered[i] ^= 0x01;
            tokens.Validate(Base64Url.EncodeToString(tampered), IssuedAt).ShouldBeNull($"bayt {i}");
        }
    }

    [Fact]
    public void HmacUnsubscribeTokens_OtherKey_Rejected()
    {
        var token = Tokens("k-" + new string('d', 40)).Create(Organization, User, IssuedAt);

        Tokens("k-" + new string('e', 40)).Validate(token, IssuedAt).ShouldBeNull();
    }

    [Fact]
    public void HmacUnsubscribeTokens_OtherUser_DifferentToken()
    {
        var tokens = Tokens("k-" + new string('f', 40));
        var mine = tokens.Create(Organization, User, IssuedAt);
        var other = tokens.Create(Organization, Guid.CreateVersion7(), IssuedAt);

        other.ShouldNotBe(mine);
        tokens.Validate(other, IssuedAt)!.UserId.ShouldNotBe(User);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("!!!!")]
    [InlineData(
        "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
    )]
    public void HmacUnsubscribeTokens_Malformed_Rejected(string token) =>
        Tokens("k-" + new string('g', 40)).Validate(token, IssuedAt).ShouldBeNull();

    [Fact]
    public void HmacUnsubscribeTokens_TooLong_Rejected() =>
        Tokens("k-" + new string('h', 40))
            .Validate(new string('A', 10_000), IssuedAt)
            .ShouldBeNull();

    private static HmacUnsubscribeTokens Tokens(string key) =>
        new(
            Options.Create(
                new WeeklySummaryOptions
                {
                    TokenKey = key,
                    AppBaseUrl = "https://app.example",
                    From = "Şirket Karnesi <ozet@example.test>",
                }
            )
        );

    [Fact]
    public void UnsubscribeTokens_Lifetime_Is30Days() =>
        IUnsubscribeTokens.Lifetime.ShouldBe(TimeSpan.FromDays(30));
}
