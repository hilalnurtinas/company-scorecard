using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Jobs.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Jobs.Queries.GetJobForQuote;

/// <summary>
/// Kazanılmış teklifin işi ve gelir planı (dört rol; spec 0011 Req 13, 15). Teklif yok, başka kurumun ya
/// da işi yok: üçü de aynı "bulunamadı" yanıtıdır (Req 16). Spec 0012 Req 14: satır durumu BEKLİYOR ·
/// GECİKTİ (gün sayısıyla) · TAHSİL EDİLDİ, <see cref="RevenueLineState"/> ile kurumun bugününe göre
/// hesaplanır; bölünmüş satırlar ayrı satırlardır.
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

/// <summary>Plan satırı: kimlik, dönem, tutar, görünen durum ve (GECİKTİ'de) gün sayısı.</summary>
public sealed record RevenueLineResponse(
    Guid Id,
    string Period,
    string Amount,
    RevenueLineDisplayStatus Status,
    int? OverdueDays
);

public sealed class GetJobForQuoteQueryHandler(
    JobBusinessRules rules,
    IJobRepository jobs,
    TimeProvider timeProvider
) : IRequestHandler<GetJobForQuoteQuery, JobResponse>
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
        var today = OrganizationClock.Today(timeProvider);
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
                .. job.Lines.Select(l =>
                {
                    var state = RevenueLineState.Of(l.Status, l.Period, today);
                    return new RevenueLineResponse(
                        l.Id,
                        l.Period.ToString(),
                        JobCodes.Amount(l.Amount),
                        state.Status,
                        state.OverdueDays
                    );
                }),
            ]
        );
    }
}
