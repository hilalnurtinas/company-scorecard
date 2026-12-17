using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Jobs.Queries.GetJobForQuote;
using CompanyScorecard.Application.Features.Jobs.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Users;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Jobs.Commands.CancelJob;

/// <summary>
/// İşi iptal et (Sahip, Finans; spec 0031 Req 1, 2, 5–7, 11–14). <see cref="Version"/> işin açıldığı andaki
/// sürümüdür. Hep-ya-hiç (Req 12): <see cref="IChainTransaction"/> içinde iş İPTAL olur (kapanış bilgisi ve gerekçe) ve
/// "İş iptal edildi" olayı (düşen satır sayısı ve tutarı; gerekçesiz) işin sürüm denetimli kaydında yazılır. Sıra:
/// bulunamadı → kapalı (409 <c>job.closed</c>) → sürüm (409). Satırlar silinmez ve yazılmaz. Gerekçe olay kaydına,
/// loglara ve hata yanıtına yazılmaz (Req 11). Kurum kimliği taşımaz (yasak 6).
/// </summary>
public sealed record CancelJobCommand(Guid Id, string? Reason, uint Version)
    : IRequest<JobResponse>,
        ISecuredRequest
{
    public string[] Roles => [UserRoleNames.Owner, UserRoleNames.Finance];
}

/// <summary>Gerekçe (AC-5): boş ya da yalnız boşluk, ya da kırpılmış hâli 500 karakterden uzun; mesaj değeri içermez.</summary>
public sealed class CancelJobCommandValidator : AbstractValidator<CancelJobCommand>
{
    public CancelJobCommandValidator()
    {
        RuleFor(x => x.Reason)
            .Cascade(CascadeMode.Stop)
            .Must(reason => Job.CheckReason(reason) != CancelReasonError.Missing)
            .WithMessage(JobBusinessRules.ReasonRequiredMessage)
            .Must(reason => Job.CheckReason(reason) is null)
            .WithMessage(JobBusinessRules.ReasonTooLongMessage);
    }
}

public sealed class CancelJobCommandHandler(
    JobBusinessRules rules,
    IJobRepository jobs,
    IEventLog eventLog,
    IChainTransaction chain,
    TimeProvider timeProvider
) : IRequestHandler<CancelJobCommand, JobResponse>
{
    public async Task<JobResponse> Handle(
        CancelJobCommand request,
        CancellationToken cancellationToken
    )
    {
        var (_, userId) = rules.EnsureSession();
        var now = timeProvider.GetUtcNow();
        var today = OrganizationClock.Today(now);
        var jobId = await chain.ExecuteAsync(
            async token =>
            {
                var job = rules.EnsureFound(await jobs.GetForUpdateAsync(request.Id, token));
                rules.EnsureActive(job);
                rules.EnsureVersionIsCurrent(job, request.Version, JobStatus.Cancelled);

                job.Cancel(request.Reason, userId, today, now);
                eventLog.Append(EventLogEntry.JobTransitioned(job, job.Lines));
                await jobs.UpdateAsync(job, request.Version, token);
                return job.Id;
            },
            cancellationToken
        );

        // Yanıt iş kimliğiyle okunur: teklifsiz işte de (spec 0036 plan R3).
        var view = rules.EnsureFound(await jobs.GetViewByIdAsync(jobId, cancellationToken));
        return JobResponse.From(view, today);
    }
}
