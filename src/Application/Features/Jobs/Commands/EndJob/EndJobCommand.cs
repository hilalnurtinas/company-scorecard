using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Jobs.Queries.GetJobForQuote;
using CompanyScorecard.Application.Features.Jobs.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Users;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Jobs.Commands.EndJob;

/// <summary>
/// Süresiz aylık tekrarlı işi sonlandır (Sahip, Finans; spec 0034 Req 1–7, 9, 10). <see cref="EndPeriod"/> son aydır
/// (<c>YYYY-AA</c>), <see cref="Version"/> işin açıldığı andaki sürümüdür. Hep-ya-hiç (Req 4, AC-6):
/// <see cref="IChainTransaction"/> içinde son aydan sonraki satırlar silinir, sözleşme tutarı aynı adımda düşer, iş
/// sonlandırılmış olarak işaretlenir ve "Sonlandırıldı" olayı işin sürüm denetimli kaydında yazılır; biri yazılamazsa
/// hiçbiri yazılmaz. Sıra: bulunamadı (başka kurumun işi aynı yanıt) → sonlandırılamaz (409 <c>job.cannot_end</c>) →
/// sürüm (409 <c>job.concurrency_conflict</c>) → son ay (400 <c>endPeriod</c>). Önce çalışan 0033 uzatması işi
/// değiştirdiyse sürüm denetimi yakalar (plan R3). Kurum kimliği taşımaz (yasak 6).
/// </summary>
public sealed record EndJobCommand(Guid Id, string? EndPeriod, uint Version)
    : IRequest<JobResponse>,
        ISecuredRequest
{
    public string[] Roles => [UserRoleNames.Owner, UserRoleNames.Finance];
}

/// <summary>Son ayın biçimi (Req 2): <c>YYYY-AA</c> değilse "Son ayı seçin."; aralık handler'da işin verisiyle.</summary>
public sealed class EndJobCommandValidator : AbstractValidator<EndJobCommand>
{
    public EndJobCommandValidator()
    {
        RuleFor(x => x.EndPeriod)
            .Must(period => Period.TryParse(period, out _))
            .WithMessage(JobBusinessRules.EndPeriodMissingMessage);
    }
}

public sealed class EndJobCommandHandler(
    JobBusinessRules rules,
    IJobRepository jobs,
    IEventLog eventLog,
    IChainTransaction chain,
    TimeProvider timeProvider
) : IRequestHandler<EndJobCommand, JobResponse>
{
    public async Task<JobResponse> Handle(
        EndJobCommand request,
        CancellationToken cancellationToken
    )
    {
        var (_, userId) = rules.EnsureSession();
        var now = timeProvider.GetUtcNow();
        var today = OrganizationClock.Today(now);
        var currentMonth = Period.FromDate(today);
        var jobId = await chain.ExecuteAsync(
            async token =>
            {
                var job = rules.EnsureFound(await jobs.GetForUpdateAsync(request.Id, token));
                rules.EnsureCanEnd(job);
                rules.EnsureEndVersionIsCurrent(job, request.Version);
                var reversed = await jobs.GetLastReversedPeriodAsync(job.Id, token);
                var (endPeriod, bounds) = rules.EnsureEndPeriod(
                    job,
                    request.EndPeriod,
                    reversed,
                    currentMonth
                );

                var removed = job.EndOpenEnded(
                    endPeriod,
                    bounds.Earliest,
                    bounds.Latest,
                    userId,
                    today
                );
                eventLog.Append(EventLogEntry.JobEnded(job, removed, now));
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
