using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.Infrastructure.Security;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;

namespace CompanyScorecard.Infrastructure.UnitTests.Security;

/// <summary>
/// Token hiçbir rol için "Admin" taşımaz: NArchitecture <c>AuthorizationBehavior</c> bu role her isteği
/// açar (docs/security.md, AuthN / AuthZ).
/// </summary>
public sealed class AccessTokenRoleTests
{
    [Fact]
    public void AccessToken_AnyRole_NeverEmitsAdmin()
    {
        var service = new JwtAccessTokenService(
            Options.Create(
                new JwtOptions
                {
                    Issuer = "test-issuer",
                    Audience = "test-audience",
                    SigningKey = new string('k', JwtOptions.MinimumSigningKeyLength),
                }
            ),
            TimeProvider.System
        );

        foreach (var role in Enum.GetValues<UserRole>())
        {
            var token = service.Create(
                new UserCredential(Guid.NewGuid(), Guid.NewGuid(), "hash", role, "Ad Soyad")
            );

            var claims = new JsonWebToken(token.Token).Claims.ToList();
            claims
                .Where(c => c.Type == SessionClaimTypes.Role)
                .Select(c => c.Value)
                .ShouldBe([role.ToName()]);
            claims.ShouldAllBe(c => !c.Value.Contains("admin", StringComparison.OrdinalIgnoreCase));
        }
    }
}
