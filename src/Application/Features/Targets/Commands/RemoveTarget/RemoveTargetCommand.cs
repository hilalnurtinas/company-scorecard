using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Targets.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Targets.Commands.RemoveTarget;

/// <summary>
/// Ay ya da elle çeyrek hedefini kaldır (yalnız Sahip; spec 0015 Req 7, plan A-1). Onay istemez; kaldırma
/// tarihçeye ve olay kaydına yazılır, hedef yeniden konabilir. Hep-ya-hiç: hedef, tarihçe ve olay tek kayıtta.
/// Sıra: yıl ve dönem (404) → hedef kaydı yok (404) → sürüm (409) → kaldırılacak hedef yok (404).
/// </summary>
public sealed record RemoveTargetCommand(int Year, TargetScope Scope, int Index, uint Version)
    : IRequest<TargetDetailResponse>,
        ISecuredRequest
{
    public string[] Roles => [UserRoleNames.Owner];
}

public sealed class RemoveTargetCommandHandler(
    TargetBusinessRules rules,
    ITargetRepository targets,
    IEventLog eventLog,
    IChainTransaction chain,
    TimeProvider timeProvider
) : IRequestHandler<RemoveTargetCommand, TargetDetailResponse>
{
    public async Task<TargetDetailResponse> Handle(
        RemoveTargetCommand request,
        CancellationToken cancellationToken
    )
    {
        var (_, userId) = rules.EnsureSession();
        var now = timeProvider.GetUtcNow();
        var today = OrganizationClock.Today(now);
        rules.EnsureSelectableYear(request.Year, today);
        rules.EnsurePeriod(request.Year, request.Scope, request.Index);
        await chain.ExecuteAsync(
            async token =>
            {
                var found = await targets.GetForUpdateAsync(
                    request.Year,
                    request.Scope,
                    request.Index,
                    token
                );
                if (found is not null)
                {
                    rules.EnsureVersionIsCurrent(found, request.Version);
                }

                var target = rules.EnsureHasTarget(found);
                var change = target.Remove(userId, today, now)!;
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
