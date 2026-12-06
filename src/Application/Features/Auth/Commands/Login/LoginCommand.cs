using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Application.Features.Auth.Rules;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Auth.Commands.Login;

/// <summary>E-posta + parolayla giriş. Anonim uç (ISecuredRequest değil). Kurum kimliği taşımaz.</summary>
public sealed record LoginCommand(string Email, string Password) : IRequest<LoginResponse>;

public sealed record LoginResponse(string AccessToken, DateTimeOffset ExpiresAt);

public sealed class LoginCommandHandler(
    IUserCredentialLookup credentialLookup,
    AuthBusinessRules rules,
    IAccessTokenService accessTokenService
) : IRequestHandler<LoginCommand, LoginResponse>
{
    public async Task<LoginResponse> Handle(
        LoginCommand request,
        CancellationToken cancellationToken
    )
    {
        var credential = await credentialLookup.FindByEmailAsync(
            User.NormalizeEmail(request.Email),
            cancellationToken
        );
        var user = rules.EnsureCredentialsAreValid(credential, request.Password);
        var token = accessTokenService.Create(user);
        return new LoginResponse(token.Token, token.ExpiresAt);
    }
}
