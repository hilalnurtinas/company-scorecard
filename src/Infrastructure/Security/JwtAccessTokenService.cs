using System.Globalization;
using System.Security.Claims;
using System.Text;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Users;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CompanyScorecard.Infrastructure.Security;

/// <summary>Erişim token'ı (JWT, HS256). Zaman yalnız enjekte edilen <see cref="TimeProvider"/>'dan.</summary>
public sealed class JwtAccessTokenService(IOptions<JwtOptions> options, TimeProvider timeProvider)
    : IAccessTokenService
{
    private readonly JsonWebTokenHandler _handler = new()
    {
        SetDefaultTimesOnTokenCreation = false,
    };

    public AccessToken Create(UserCredential user)
    {
        var settings = options.Value;
        var now = timeProvider.GetUtcNow();
        var expiresAt = now.AddMinutes(settings.AccessTokenMinutes);
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            Subject = new ClaimsIdentity([
                new Claim(SessionClaimTypes.UserId, user.UserId.ToString()),
                new Claim(SessionClaimTypes.OrganizationId, user.OrganizationId.ToString()),
                new Claim(SessionClaimTypes.Role, user.Role.ToName()),
                new Claim(
                    SessionClaimTypes.SessionVersion,
                    user.SessionVersion.ToString(CultureInfo.InvariantCulture)
                ),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.CreateVersion7(now).ToString()),
            ]),
            SigningCredentials = new SigningCredentials(
                CreateSigningKey(settings.SigningKey),
                SecurityAlgorithms.HmacSha256
            ),
        };
        return new AccessToken(_handler.CreateToken(descriptor), expiresAt);
    }

    public static SymmetricSecurityKey CreateSigningKey(string signingKey) =>
        new(Encoding.UTF8.GetBytes(signingKey));
}
