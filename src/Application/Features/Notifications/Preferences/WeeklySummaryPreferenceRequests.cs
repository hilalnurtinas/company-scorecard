using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Notifications.Rules;
using CompanyScorecard.Domain.Users;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Notifications.Preferences;

/// <summary>Oturumdaki kullanıcının etkin tercihi (satır yoksa rol varsayılanı) ve özetin gideceği kendi adresi.</summary>
public sealed record WeeklySummaryPreferenceResponse(bool Enabled, string Email);

/// <summary>
/// Kendi haftalık özet tercihim (spec 0038 Req 10; dört rol). Kurum ve kullanıcı yalnız oturumdan (yasak 6); başka
/// kullanıcının tercihi okunamaz — istekte kullanıcı kimliği yoktur.
/// </summary>
public sealed record GetMyWeeklySummaryPreferenceQuery
    : IRequest<WeeklySummaryPreferenceResponse>,
        ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

public sealed class GetMyWeeklySummaryPreferenceQueryHandler(
    NotificationBusinessRules rules,
    IWeeklySummaryStore store
) : IRequestHandler<GetMyWeeklySummaryPreferenceQuery, WeeklySummaryPreferenceResponse>
{
    public async Task<WeeklySummaryPreferenceResponse> Handle(
        GetMyWeeklySummaryPreferenceQuery request,
        CancellationToken cancellationToken
    )
    {
        var (_, userId) = rules.EnsureSession();
        var user = await store.GetUserAsync(userId, cancellationToken)
            ?? throw new UnauthenticatedException();
        return new WeeklySummaryPreferenceResponse(user.Enabled, user.Email);
    }
}

/// <summary>
/// Kendi haftalık özet tercihimi değiştiririm (spec 0038 Req 10; dört rol, Görüntüleyici dahil — yalnız kendi tercihi).
/// Sahip başkasının tercihini değiştiremez: istekte kullanıcı kimliği yoktur. Olay kaydına yazılmaz (Req 12).
/// </summary>
public sealed record SetMyWeeklySummaryPreferenceCommand(bool? Enabled)
    : IRequest<WeeklySummaryPreferenceResponse>,
        ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

public sealed class SetMyWeeklySummaryPreferenceCommandValidator
    : AbstractValidator<SetMyWeeklySummaryPreferenceCommand>
{
    public SetMyWeeklySummaryPreferenceCommandValidator() =>
        RuleFor(c => c.Enabled).NotNull().WithMessage("Tercih seçilmeli.");
}

public sealed class SetMyWeeklySummaryPreferenceCommandHandler(
    NotificationBusinessRules rules,
    IWeeklySummaryStore store,
    TimeProvider timeProvider
) : IRequestHandler<SetMyWeeklySummaryPreferenceCommand, WeeklySummaryPreferenceResponse>
{
    public async Task<WeeklySummaryPreferenceResponse> Handle(
        SetMyWeeklySummaryPreferenceCommand request,
        CancellationToken cancellationToken
    )
    {
        var (_, userId) = rules.EnsureSession();
        _ = await store.GetUserAsync(userId, cancellationToken)
            ?? throw new UnauthenticatedException();
        await store.SetPreferenceAsync(
            userId,
            request.Enabled!.Value,
            timeProvider.GetUtcNow(),
            cancellationToken
        );
        var user = await store.GetUserAsync(userId, cancellationToken)
            ?? throw new UnauthenticatedException();
        return new WeeklySummaryPreferenceResponse(user.Enabled, user.Email);
    }
}
