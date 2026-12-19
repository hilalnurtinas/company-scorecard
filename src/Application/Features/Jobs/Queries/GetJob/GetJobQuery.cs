using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Jobs.Queries.GetJobForQuote;
using CompanyScorecard.Application.Features.Jobs.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Jobs.Queries.GetJob;

/// <summary>
/// İş paneli (dört rol; spec 0037 Req 3, 7, 8, 9): işin özeti, kaynağı, gelir planı ve iş düzeyindeki olayları. İş yok ya
/// da başka kurumun: aynı "bulunamadı" yanıtı (varlık sızdırılmaz). Kurallar tek yerde (spec Constraints, plan R4): iş
/// <see cref="JobResponse.From"/> ile — teklif panelindeki İş bölümüyle aynı hesap. Panelin açılması olay kaydına yazılmaz.
/// </summary>
public sealed record GetJobQuery(Guid Id) : IRequest<JobDetailResponse>, ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

/// <summary>
/// İş paneli yanıtı: iş (<see cref="JobResponse"/>), müşteri unvanı, kaynak (tekliften açılan işte teklif kimliği ve
/// numarası, teklifsiz işte konu) ve olaylar eskiden yeniye.
/// </summary>
public sealed record JobDetailResponse(
    JobResponse Job,
    string CustomerTitle,
    Guid? QuoteId,
    string? QuoteNumber,
    string? Subject,
    IReadOnlyList<JobEventResponse> Events
);

/// <summary>İş olayının paneldeki türü (spec 0037 Req 7).</summary>
public enum JobEventKind
{
    /// <summary>İşin teklifi kazanıldı (varlık teklif).</summary>
    Won = 1,

    /// <summary>Teklifsiz iş açıldı (spec 0036).</summary>
    JobOpened,

    /// <summary>Süresiz iş sonlandırıldı (spec 0034).</summary>
    JobEnded,

    /// <summary>İş tamamlandı (spec 0031).</summary>
    JobCompleted,

    /// <summary>İş iptal edildi (spec 0031); gerekçe yok.</summary>
    JobCancelled,
}

/// <summary>Geçmiş satırı: tür, zaman, yapanın adı; kazanmada teklif numarası, sonlandırmada son ay (<c>YYYY-AA</c>).</summary>
public sealed record JobEventResponse(
    JobEventKind Kind,
    DateTimeOffset OccurredAt,
    string UserName,
    string? QuoteNumber,
    string? EndPeriod
)
{
    public static JobEventResponse From(JobEventView view) =>
        new(
            view.Type switch
            {
                EventLogType.Won => JobEventKind.Won,
                EventLogType.JobOpened => JobEventKind.JobOpened,
                EventLogType.JobEnded => JobEventKind.JobEnded,
                EventLogType.JobCompleted => JobEventKind.JobCompleted,
                EventLogType.JobCancelled => JobEventKind.JobCancelled,
                _ => throw new InvalidOperationException("Bilinmeyen iş olayı."),
            },
            view.OccurredAt,
            view.UserName,
            view.Type == EventLogType.Won ? view.QuoteNumber : null,
            view.Type == EventLogType.JobEnded ? view.EndPeriod?.ToString() : null
        );
}

public sealed class GetJobQueryHandler(
    JobBusinessRules rules,
    IJobRepository jobs,
    TimeProvider timeProvider
) : IRequestHandler<GetJobQuery, JobDetailResponse>
{
    public async Task<JobDetailResponse> Handle(
        GetJobQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var detail = rules.EnsureFound(
            await jobs.GetDetailByIdAsync(request.Id, cancellationToken)
        );
        var events = await jobs.ListEventsAsync(request.Id, cancellationToken);
        return new JobDetailResponse(
            JobResponse.From(detail.Job, OrganizationClock.Today(timeProvider)),
            detail.CustomerTitle,
            detail.QuoteId,
            detail.QuoteNumber,
            detail.Subject,
            [.. events.Select(JobEventResponse.From)]
        );
    }
}
