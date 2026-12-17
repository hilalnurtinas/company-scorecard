using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Jobs.Queries.GetJobForQuote;
using CompanyScorecard.Application.Features.Jobs.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Jobs.Commands.CompleteJob;

/// <summary>
/// İşi tamamla (Sahip, Finans; spec 0031 Req 1–4, 11–14). <see cref="Version"/> işin açıldığı andaki sürümüdür.
/// Hep-ya-hiç (Req 12): <see cref="IChainTransaction"/> içinde iş TAMAMLANDI olur ve "İş tamamlandı" olayı işin sürüm
/// denetimli kaydında yazılır; biri yazılamazsa hiçbiri yazılmaz. Sıra: bulunamadı (başka kurumun işi aynı yanıt) →
/// kapalı (409 <c>job.closed</c>) → sürüm (409) → tahsil bekleyen satır (409 <c>job.has_open_lines</c>). Eşzamanlı
/// satır işlemiyle yarışı veritabanı tetikleyicisi son savunma olarak keser (plan R2). Satırlar yazılmaz. Kurum
/// kimliği taşımaz (yasak 6).
/// </summary>
public sealed record CompleteJobCommand(Guid Id, uint Version)
    : IRequest<JobResponse>,
        ISecuredRequest
{
    public string[] Roles => [UserRoleNames.Owner, UserRoleNames.Finance];
}

public sealed class CompleteJobCommandHandler(
    JobBusinessRules rules,
    IJobRepository jobs,
    IEventLog eventLog,
    IChainTransaction chain,
    TimeProvider timeProvider
) : IRequestHandler<CompleteJobCommand, JobResponse>
{
    public async Task<JobResponse> Handle(
        CompleteJobCommand request,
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
                rules.EnsureVersionIsCurrent(job, request.Version, JobStatus.Completed);
                rules.EnsureNotOpenEnded(job);
                rules.EnsureNoOpenLines(job);

                job.Complete(job.Lines, userId, today, now);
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
