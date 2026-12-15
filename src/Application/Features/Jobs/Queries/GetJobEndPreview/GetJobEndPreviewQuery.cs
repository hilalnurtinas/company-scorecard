using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Jobs.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Users;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Jobs.Queries.GetJobEndPreview;

/// <summary>
/// Sonlandırma önizlemesi (Sahip, Finans; spec 0034 Req 3, plan R1): sonlandırmayla aynı uygunluk (409
/// <c>job.cannot_end</c>) ve son ay kuralları (400 <c>endPeriod</c>); silinecek satırların sayısı ve tutarı, kalan satır
/// sayısı, yeni sözleşme tutarı (= kalan satırların toplamı), tahsil edilmiş satırların sayısı ve tutarı, seçilebilecek
/// aralık. Hiçbir şey yazılmaz; önyüz tutar hesaplamaz (yasak 7). Başka kurumun işi "bulunamadı".
/// </summary>
public sealed record GetJobEndPreviewQuery(Guid Id, string? EndPeriod)
    : IRequest<JobEndPreviewResponse>,
        ISecuredRequest
{
    public string[] Roles => [UserRoleNames.Owner, UserRoleNames.Finance];
}

/// <summary>Önizleme: dönemler <c>YYYY-AA</c>, tutarlar değişmez kültürde tam tutar (<c>360000.00</c>).</summary>
public sealed record JobEndPreviewResponse(
    string EndPeriod,
    string EarliestPeriod,
    string LatestPeriod,
    int RemovedCount,
    string RemovedAmount,
    int RemainingCount,
    string NewContractAmount,
    int CollectedCount,
    string CollectedAmount
);

/// <summary>Son ayın biçimi (Req 2): <c>YYYY-AA</c> değilse "Son ayı seçin.".</summary>
public sealed class GetJobEndPreviewQueryValidator : AbstractValidator<GetJobEndPreviewQuery>
{
    public GetJobEndPreviewQueryValidator()
    {
        RuleFor(x => x.EndPeriod)
            .Must(period => Period.TryParse(period, out _))
            .WithMessage(JobBusinessRules.EndPeriodMissingMessage);
    }
}

public sealed class GetJobEndPreviewQueryHandler(
    JobBusinessRules rules,
    IJobRepository jobs,
    TimeProvider timeProvider
) : IRequestHandler<GetJobEndPreviewQuery, JobEndPreviewResponse>
{
    public async Task<JobEndPreviewResponse> Handle(
        GetJobEndPreviewQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var currentMonth = Period.FromDate(OrganizationClock.Today(timeProvider));
        var job = rules.EnsureFound(await jobs.GetForUpdateAsync(request.Id, cancellationToken));
        try
        {
            rules.EnsureCanEnd(job);
            var reversed = await jobs.GetLastReversedPeriodAsync(job.Id, cancellationToken);
            var (endPeriod, bounds) = rules.EnsureEndPeriod(
                job,
                request.EndPeriod,
                reversed,
                currentMonth
            );

            var removed = job.LinesAfter(endPeriod);
            var removedAmount = removed.Sum(l => l.Amount);
            var collected = job.Lines.Where(l => l.Status == RevenueLineStatus.Collected).ToList();
            return new JobEndPreviewResponse(
                endPeriod.ToString(),
                bounds.Earliest.ToString(),
                bounds.Latest.ToString(),
                removed.Count,
                JobCodes.Amount(removedAmount),
                job.Lines.Count - removed.Count,
                JobCodes.Amount(job.ContractAmount - removedAmount),
                collected.Count,
                JobCodes.Amount(collected.Sum(l => l.Amount))
            );
        }
        finally
        {
            // Okuma: iş izlenmeden bırakılır, hiçbir şey yazılmaz.
            jobs.Detach(job);
        }
    }
}
