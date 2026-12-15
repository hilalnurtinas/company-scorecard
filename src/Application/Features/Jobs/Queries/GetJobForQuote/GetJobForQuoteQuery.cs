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
/// hesaplanır; bölünmüş satırlar ayrı satırlardır. Spec 0031: iptal edilmiş işin tahsil edilmemiş satırı İPTAL.
/// </summary>
public sealed record GetJobForQuoteQuery(Guid QuoteId) : IRequest<JobResponse>, ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

/// <summary>
/// İş; tutarlar değişmez kültürde tam tutar (<c>416666.83</c>), dönem <c>YYYY-AA</c>. Spec 0031: sürüm (geçiş
/// isteğinde geri gönderilir), kapanış günü, kapatanın adı, iptal gerekçesi ve satır özeti (sunucu hesaplar; önyüz
/// toplamaz — yasak 7). Spec 0032 (plan R6): <see cref="MonthlyAmount"/> yalnız aylık tekrarlıda, sözleşme tutarı ÷
/// açılıştaki satır sayısı (tam bölünür); satırlardan okunmaz — kısmi tahsilat satırı böler (BR-8). Spec 0033 (plan
/// R1): süresizde saklanan aylık bedel (sözleşme ÷ satır süresizde sabit değildir). Spec 0034 (Req 8): sonlandırılmış
/// süresizde son ay (<c>YYYY-AA</c>), sonlandırma günü ve sonlandıranın adı.
/// </summary>
public sealed record JobResponse(
    Guid Id,
    string Number,
    JobStatus Status,
    string ContractAmount,
    DateOnly WonDate,
    AllocationTemplate Template,
    int Installments,
    string StartPeriod,
    IReadOnlyList<RevenueLineResponse> Lines,
    uint Version,
    DateOnly? ClosedOn,
    string? ClosedBy,
    string? CancelReason,
    JobLineSummaryResponse LineSummary,
    string? MonthlyAmount,
    string? EndedPeriod,
    DateOnly? EndedOn,
    string? EndedBy
)
{
    /// <summary>Görünümden yanıt; satır durumu işin durumuyla kurumun bugününe göre (<see cref="RevenueLineState"/>).</summary>
    public static JobResponse From(JobView job, DateOnly today)
    {
        var collected = job.Lines.Where(l => l.Status == RevenueLineStatus.Collected).ToList();
        var open = job.Lines.Where(l => l.Status != RevenueLineStatus.Collected).ToList();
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
                    var state = RevenueLineState.Of(l.Status, l.Period, today, job.Status);
                    return new RevenueLineResponse(
                        l.Id,
                        l.Period.ToString(),
                        JobCodes.Amount(l.Amount),
                        state.Status,
                        state.OverdueDays
                    );
                }),
            ],
            job.Version,
            job.ClosedOn,
            job.ClosedByName,
            job.CancelReason,
            new JobLineSummaryResponse(
                collected.Count,
                JobCodes.Amount(collected.Sum(l => l.Amount)),
                open.Count,
                JobCodes.Amount(open.Sum(l => l.Amount))
            ),
            MonthlyAmountOf(job),
            job.EndedPeriod?.ToString(),
            job.EndedOn,
            job.EndedByName
        );
    }

    private static string? MonthlyAmountOf(JobView job) =>
        job.Template switch
        {
            AllocationTemplate.Recurring => JobCodes.Amount(job.ContractAmount / job.Installments),
            AllocationTemplate.RecurringOpenEnded when job.MonthlyAmount is { } monthly =>
                JobCodes.Amount(monthly),
            AllocationTemplate.RecurringOpenEnded => throw new InvalidOperationException(
                "Süresiz işin aylık bedeli yok."
            ),
            _ => null,
        };
}

/// <summary>
/// Satır özeti (spec 0031 Req 4, 5; plan R8): tahsil edilmiş ve tahsil edilmemiş (BEKLİYOR, GECİKTİ; iptal işte
/// İPTAL) satır sayısı ve kuruşlu toplamı, değişmez kültürde.
/// </summary>
public sealed record JobLineSummaryResponse(
    int CollectedCount,
    string CollectedAmount,
    int OpenCount,
    string OpenAmount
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
        return JobResponse.From(job, OrganizationClock.Today(timeProvider));
    }
}
