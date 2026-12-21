using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Auth.Commands.Logout;

/// <summary>
/// Çıkış (spec 0039 Req 7): cookie'deki token'ın zincirini iptal eder. Oturumsuz ve idempotent: token yoksa,
/// tanınmıyorsa ya da zincir zaten kapalıysa hiçbir şey yapmaz. Cookie'yi WebAPI siler.
/// </summary>
public sealed record LogoutCommand(string? Token) : IRequest
{
    public override string ToString() => "LogoutCommand { *** }";
}

public sealed class LogoutCommandHandler(
    IRefreshSessionLookup lookup,
    IRefreshSessionStore store,
    IRefreshTokenFactory refreshTokens,
    TimeProvider timeProvider
) : IRequestHandler<LogoutCommand>
{
    private const int MaxAttempts = 3;

    public async Task Handle(LogoutCommand request, CancellationToken cancellationToken)
    {
        if (
            request.Token
            is not { Length: > 0 and <= Refresh.RefreshSessionCommandHandler.MaxTokenLength } token
        )
        {
            return;
        }

        var key = await lookup.FindByTokenHashAsync(refreshTokens.Hash(token), cancellationToken);
        if (key is null)
        {
            return;
        }

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            await using var scope = store.Open(key.OrganizationId);
            var session = await scope.FindAsync(key.ChainId, cancellationToken);
            if (session is null || !session.Revoke(timeProvider.GetUtcNow()))
            {
                return;
            }

            if (await scope.TrySaveAsync(cancellationToken))
            {
                return;
            }
        }
    }
}
