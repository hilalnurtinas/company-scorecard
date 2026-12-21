using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Users;
using Microsoft.Extensions.Logging;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Auth.Commands.Refresh;

/// <summary>
/// Oturumsuz yenileme (spec 0039 Req 4–6, 9; ADR-0014). Token yalnız cookie'den gelir; istekte kurum ya da kullanıcı
/// alanı yoktur. Kurum ve kullanıcı yalnız zincir kaydından okunur.
/// </summary>
public sealed record RefreshSessionCommand(string? Token) : IRequest<SessionTokens>
{
    public override string ToString() => "RefreshSessionCommand { *** }";
}

/// <summary>
/// Özetten zincir (dar istisna) → zincirin kurumuna bağlı bağlam → kullanıcının erişimi ve oturum sürümü → döndürme,
/// tolerans ya da zincir iptali → güncel rol ve <c>sv</c> ile yeni erişim token'ı. Eşzamanlı iki döndürmeden ikincisi
/// iyimser kilide takılır ve zinciri yeniden okur (artık tolerans penceresindeki önceki token'dır). Token, özet ve
/// cookie değeri loglanmaz; çalınma belirtisiyle iptal yalnız kimliklerle uyarıdır.
/// </summary>
public sealed partial class RefreshSessionCommandHandler(
    IRefreshSessionLookup lookup,
    IRefreshSessionStore store,
    IRefreshTokenFactory refreshTokens,
    IAccessTokenService accessTokenService,
    TimeProvider timeProvider,
    ILogger<RefreshSessionCommandHandler> logger
) : IRequestHandler<RefreshSessionCommand, SessionTokens>
{
    /// <summary>Token 43 karakterlik base64url'dir; çok uzun değer özetlenmeden reddedilir.</summary>
    public const int MaxTokenLength = 128;

    private const int MaxAttempts = 3;

    public async Task<SessionTokens> Handle(
        RefreshSessionCommand request,
        CancellationToken cancellationToken
    )
    {
        if (request.Token is not { Length: > 0 and <= MaxTokenLength } token)
        {
            throw new RefreshSessionInvalidException();
        }

        var presented = refreshTokens.Hash(token);
        var key = await lookup.FindByTokenHashAsync(presented, cancellationToken)
            ?? throw new RefreshSessionInvalidException();
        for (var attempt = 1; ; attempt++)
        {
            var now = timeProvider.GetUtcNow();
            await using var scope = store.Open(key.OrganizationId);
            var session = await scope.FindAsync(key.ChainId, cancellationToken)
                ?? throw new RefreshSessionInvalidException();
            var user = await scope.FindUserAsync(session.UserId, cancellationToken);
            if (user is not { IsActive: true } || user.SessionVersion != session.SessionVersion)
            {
                // Rol değişti ya da erişim kapandı (spec 0024): zincir kapanır, istek reddedilir.
                if (session.Revoke(now))
                {
                    await scope.TrySaveAsync(cancellationToken);
                }

                throw new RefreshSessionInvalidException();
            }

            var next = refreshTokens.Create();
            switch (session.Use(presented, next.Hash, now))
            {
                case RefreshOutcome.Rotated:
                    if (!await scope.TrySaveAsync(cancellationToken))
                    {
                        if (attempt < MaxAttempts)
                        {
                            continue;
                        }

                        throw new RefreshSessionInvalidException();
                    }

                    return Issue(
                        user,
                        new IssuedRefreshToken(next.Value, session.CurrentTokenExpiresAt - now)
                    );
                case RefreshOutcome.Grace:
                    return Issue(user, null);
                case RefreshOutcome.ReuseRevoked:
                    if (!await scope.TrySaveAsync(cancellationToken) && attempt < MaxAttempts)
                    {
                        continue;
                    }

                    LogChainRevoked(session.UserId, session.OrganizationId, session.Id);
                    throw new RefreshSessionInvalidException();
                default:
                    throw new RefreshSessionInvalidException();
            }
        }
    }

    private SessionTokens Issue(UserCredential user, IssuedRefreshToken? refresh)
    {
        var token = accessTokenService.Create(user);
        return new SessionTokens(token.Token, token.ExpiresAt, refresh);
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Yenileme token'ı tolerans penceresinden sonra yeniden kullanıldı; oturum zinciri iptal edildi. Kullanıcı {UserId}, kurum {OrganizationId}, zincir {ChainId}"
    )]
    private partial void LogChainRevoked(Guid userId, Guid organizationId, Guid chainId);
}
