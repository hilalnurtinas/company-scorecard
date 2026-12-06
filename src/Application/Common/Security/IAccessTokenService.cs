using CompanyScorecard.Application.Common.Persistence;

namespace CompanyScorecard.Application.Common.Security;

public interface IAccessTokenService
{
    AccessToken Create(UserCredential user);
}

public sealed record AccessToken(string Token, DateTimeOffset ExpiresAt);
