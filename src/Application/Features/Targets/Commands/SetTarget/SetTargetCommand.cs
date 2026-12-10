using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Targets.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.Domain.Users;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Targets.Commands.SetTarget;

/// <summary>
/// Ay ya da elle çeyrek hedefini koy veya değiştir (yalnız Sahip; spec 0015 Req 7–11). <see cref="Amount"/>
/// tr-TR kuruşsuz metindir (sunucu ayrıştırır, plan R8). <see cref="Version"/> panelin açıldığı andaki
/// sürümdür; hedef kaydı hiç yoksa gönderilmez. Hep-ya-hiç (Req 11): <see cref="IChainTransaction"/> içinde
/// hedef, tarihçe satırı ve "Hedef değişti" olayı tek kayıtta yazılır. Aynı değer değişiklik değildir: hiçbir
/// şey yazılmaz, güncel panel döner. Sıra: yıl ve dönem (404) → sürüm (409). Kurum kimliği taşımaz (yasak 6).
/// </summary>
public sealed record SetTargetCommand(
    int Year,
    TargetScope Scope,
    int Index,
    string? Amount,
    uint? Version
) : IRequest<TargetDetailResponse>, ISecuredRequest
{
    public string[] Roles => [UserRoleNames.Owner];
}

/// <summary>Tutar (AC-4): boş, sayı değil, kuruşlu, 0, negatif → ilk mesaj; üst sınırı aşan → ikinci mesaj.</summary>
public sealed class SetTargetCommandValidator : AbstractValidator<SetTargetCommand>
{
    public SetTargetCommandValidator()
    {
        RuleFor(x => x.Amount)
            .Cascade(CascadeMode.Stop)
            .Must(amount => Check(amount) != TargetAmountError.Invalid)
            .WithMessage(TargetBusinessRules.AmountInvalidMessage)
            .Must(amount => Check(amount) is null)
            .WithMessage(TargetBusinessRules.AmountTooLargeMessage);
    }

    private static TargetAmountError? Check(string? amount) =>
        TargetAmount.TryParse(amount, out _, out var error) ? null : error;
}

public sealed class SetTargetCommandHandler(
    TargetBusinessRules rules,
    ITargetRepository targets,
    IEventLog eventLog,
    IChainTransaction chain,
    TimeProvider timeProvider
) : IRequestHandler<SetTargetCommand, TargetDetailResponse>
{
    public async Task<TargetDetailResponse> Handle(
        SetTargetCommand request,
        CancellationToken cancellationToken
    )
    {
        var (organizationId, userId) = rules.EnsureSession();
        var now = timeProvider.GetUtcNow();
        var today = OrganizationClock.Today(now);
        rules.EnsureSelectableYear(request.Year, today);
        rules.EnsurePeriod(request.Year, request.Scope, request.Index);
        if (!TargetAmount.TryParse(request.Amount, out var amount, out _))
        {
            // Doğrulayıcı bu isteği handler'a ulaştırmaz; savunma derinliği.
            throw new InvalidOperationException("Hedef tutarı doğrulanmadı.");
        }

        await chain.ExecuteAsync(
            async token =>
            {
                var target = await targets.GetForUpdateAsync(
                    request.Year,
                    request.Scope,
                    request.Index,
                    token
                );
                rules.EnsureVersionIsCurrent(target, request.Version);
                if (target is null)
                {
                    target = Target.New(
                        organizationId,
                        request.Year,
                        request.Scope,
                        request.Index,
                        now
                    );
                    targets.Add(target);
                }

                var change = target.Set(amount, userId, today, now);
                if (change is null)
                {
                    return false;
                }

                targets.AddChange(change);
                eventLog.Append(EventLogEntry.TargetChanged(target, change));
                await targets.SaveAsync(target, request.Version, token);
                return true;
            },
            cancellationToken
        );

        return await TargetSheet.DetailAsync(
            targets,
            request.Year,
            request.Scope,
            request.Index,
            today,
            cancellationToken
        );
    }
}
