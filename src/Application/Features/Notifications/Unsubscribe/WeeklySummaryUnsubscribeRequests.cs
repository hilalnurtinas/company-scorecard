using CompanyScorecard.Application.Common.Notifications;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Notifications.Rules;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Notifications.Unsubscribe;

/// <summary>Kapatma sayfası: kurum adı ve maskeli adres (spec 0038 Req 11).</summary>
public sealed record WeeklySummaryUnsubscribePreview(string OrganizationName, string MaskedEmail);

/// <summary>
/// Oturumsuz kapatma sayfası (spec 0038 Req 11, 13; plan R7). Oturum yoktur (<c>ISecuredRequest</c> değil); kurum ve
/// kullanıcı yalnız imzalı bağlantıdan çözülür, okuma o kurumun kiracı filtresi altındadır. HİÇBİR ŞEY YAZMAZ: e-posta
/// tarayıcılarının bağlantıyı önceden açması özeti kapatmaz. Her geçersiz bağlantı aynı "bulunamadı" yanıtını alır.
/// </summary>
public sealed record PreviewWeeklySummaryUnsubscribeQuery(string? Token)
    : IRequest<WeeklySummaryUnsubscribePreview>;

public sealed class PreviewWeeklySummaryUnsubscribeQueryHandler(
    IUnsubscribeTokens tokens,
    IWeeklySummaryStore store,
    TimeProvider timeProvider
) : IRequestHandler<PreviewWeeklySummaryUnsubscribeQuery, WeeklySummaryUnsubscribePreview>
{
    public async Task<WeeklySummaryUnsubscribePreview> Handle(
        PreviewWeeklySummaryUnsubscribeQuery request,
        CancellationToken cancellationToken
    )
    {
        var claims = WeeklySummaryLink.Resolve(tokens, request.Token, timeProvider);
        var target = await store.FindForLinkAsync(
            claims.OrganizationId,
            claims.UserId,
            cancellationToken
        ) ?? throw NotificationBusinessRules.LinkNotFound();
        return new WeeklySummaryUnsubscribePreview(
            target.OrganizationName,
            WeeklySummaryLink.MaskEmail(target.Email)
        );
    }
}

/// <summary>
/// Oturumsuz kapatma (spec 0038 Req 11): yalnız bağlantının kullanıcısının özet tercihini kapatır; zaten kapalıysa da
/// başarılıdır. Kurum ve kullanıcı yalnız bağlantıdan; yazma o kurumun kiracı filtresi altında. Olay kaydına yazılmaz.
/// </summary>
public sealed record UnsubscribeWeeklySummaryCommand(string? Token) : IRequest<bool>;

public sealed class UnsubscribeWeeklySummaryCommandHandler(
    IUnsubscribeTokens tokens,
    IWeeklySummaryStore store,
    TimeProvider timeProvider
) : IRequestHandler<UnsubscribeWeeklySummaryCommand, bool>
{
    public async Task<bool> Handle(
        UnsubscribeWeeklySummaryCommand request,
        CancellationToken cancellationToken
    )
    {
        var claims = WeeklySummaryLink.Resolve(tokens, request.Token, timeProvider);
        if (
            !await store.DisableForLinkAsync(
                claims.OrganizationId,
                claims.UserId,
                timeProvider.GetUtcNow(),
                cancellationToken
            )
        )
        {
            throw NotificationBusinessRules.LinkNotFound();
        }

        return true;
    }
}

/// <summary>Bağlantının çözümü ve adresin maskelenmesi (iki isteğin ortak yolu).</summary>
public static class WeeklySummaryLink
{
    public static UnsubscribeTokenClaims Resolve(
        IUnsubscribeTokens tokens,
        string? token,
        TimeProvider timeProvider
    )
    {
        if (
            string.IsNullOrWhiteSpace(token)
            || token.Length > NotificationBusinessRules.TokenMaxLength
        )
        {
            throw NotificationBusinessRules.LinkNotFound();
        }

        return tokens.Validate(token, timeProvider.GetUtcNow())
            ?? throw NotificationBusinessRules.LinkNotFound();
    }

    /// <summary>Maskeli adres: yerel kısmın ilk harfi, <c>***</c> ve alan adı (<c>a***@boreas.example</c>).</summary>
    public static string MaskEmail(string email)
    {
        ArgumentException.ThrowIfNullOrEmpty(email);
        var at = email.LastIndexOf('@');
        if (at <= 0)
        {
            return "***";
        }

        return string.Concat(email.AsSpan(0, 1), "***", email.AsSpan(at));
    }
}
