using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Application.Features.Auth.Rules;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Auth.Commands.Login;

/// <summary>
/// E-posta + parolayla giriş. Anonim uç (ISecuredRequest değil). Kurum kimliği taşımaz. Yeni bir oturum zinciri
/// başlatır (spec 0039 Req 3): yenileme token'ı yalnız WebAPI'ye döner, cookie'ye yazılır.
/// </summary>
public sealed record LoginCommand(string Email, string Password) : IRequest<SessionTokens>
{
    public override string ToString() => "LoginCommand { *** }";
}

/// <summary>Erişim token'ı yanıtı (davet kabulü; spec 0024).</summary>
public sealed record LoginResponse(string AccessToken, DateTimeOffset ExpiresAt);

public sealed class LoginCommandHandler(
    IUserCredentialLookup credentialLookup,
    AuthBusinessRules rules,
    IAccessTokenService accessTokenService,
    IRefreshTokenFactory refreshTokens,
    IRefreshSessionStore sessions,
    TimeProvider timeProvider
) : IRequestHandler<LoginCommand, SessionTokens>
{
    public async Task<SessionTokens> Handle(
        LoginCommand request,
        CancellationToken cancellationToken
    )
    {
        var credential = await credentialLookup.FindByEmailAsync(
            User.NormalizeEmail(request.Email),
            cancellationToken
        );
        var user = rules.EnsureCredentialsAreValid(credential, request.Password);
        var now = timeProvider.GetUtcNow();
        var refresh = refreshTokens.Create();
        var session = RefreshSession.Start(
            user.OrganizationId,
            user.UserId,
            user.SessionVersion,
            refresh.Hash,
            now
        );
        await sessions.AddAsync(session, cancellationToken);
        var token = accessTokenService.Create(user);
        return new SessionTokens(
            token.Token,
            token.ExpiresAt,
            new IssuedRefreshToken(refresh.Value, session.CurrentTokenExpiresAt - now)
        );
    }
}
