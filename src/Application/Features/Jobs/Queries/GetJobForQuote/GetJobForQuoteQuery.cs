using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Jobs.Rules;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Jobs.Queries.GetJobForQuote;

/// <summary>
/// Kazanılmış teklifin işi ve gelir planı (dört rol; spec 0011 Req 13, 15). Teklif yok, başka kurumun ya
/// da işi yok: üçü de aynı "bulunamadı" yanıtıdır (Req 16).
/// </summary>
public sealed record GetJobForQuoteQuery(Guid QuoteId) : IRequest<JobResponse>, ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

/// <summary>İş; tutarlar değişmez kültürde tam tutar (<c>416666.83</c>), dönem <c>YYYY-AA</c>.</summary>
public sealed record JobResponse(
    Guid Id,
    string Number,
    JobStatus Status,
    string ContractAmount,
    DateOnly WonDate,
    AllocationTemplate Template,
    int Installments,
    string StartPeriod,
    IReadOnlyList<RevenueLineResponse> Lines
);

/// <summary>Plan satırı: dönem, tutar, durum.</summary>
public sealed record RevenueLineResponse(string Period, string Amount, RevenueLineStatus Status);

public sealed class GetJobForQuoteQueryHandler(JobBusinessRules rules, IJobRepository jobs)
    : IRequestHandler<GetJobForQuoteQuery, JobResponse>
{
    public async Task<JobResponse> Handle(
        GetJobForQuoteQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var job = rules.EnsureFound(
            await jobs.GetByQuoteIdAsync(request.QuoteId, cancellationToken)
        );
        return new JobResponse(
            job.Id,
            job.Number,
            job.Status,
            JobCodes.Amount(job.ContractAmount),
            job.WonDate,
            job.Template,
            job.Installments,
            job.StartPeriod.ToString(),
            [
                .. job.Lines.Select(l => new RevenueLineResponse(
                    l.Period.ToString(),
                    JobCodes.Amount(l.Amount),
                    l.Status
                )),
            ]
        );
    }
}
