using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Quotes.Rules;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Quotes.Queries.GetQuoteHistory;

/// <summary>
/// Teklifin olay kaydı, eskiden yeniye (dört rol; spec 0007 Req 8, 12). Başka kurumun teklifi
/// "bulunamadı"dır (Req 13). Açıklama metni yoktur (Req 7).
/// </summary>
public sealed record GetQuoteHistoryQuery(Guid Id)
    : IRequest<IReadOnlyList<QuoteEventResponse>>,
        ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

public sealed class GetQuoteHistoryQueryHandler(
    QuoteBusinessRules rules,
    IQuoteRepository quotes,
    IEventLog eventLog
) : IRequestHandler<GetQuoteHistoryQuery, IReadOnlyList<QuoteEventResponse>>
{
    public async Task<IReadOnlyList<QuoteEventResponse>> Handle(
        GetQuoteHistoryQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        rules.EnsureFound(await quotes.GetViewAsync(request.Id, cancellationToken));
        var events = await eventLog.ListForQuoteAsync(request.Id, cancellationToken);
        return
        [
            .. events.Select(e => new QuoteEventResponse(
                e.Type,
                e.FromStatus,
                e.ToStatus,
                e.Date,
                e.LossReason,
                e.RevisionNo is { } no ? QuoteRevision.LabelOf(no) : null,
                e.OccurredAt,
                e.UserName,
                e.JobNumber,
                e.AllocationTemplate,
                e.Installments,
                e.EndPeriod?.ToString()
            )),
        ];
    }
}

/// <summary>
/// Geçmiş satırı: kod, tarih, kim, ne zaman (açıklama metni yok); revizyon olaylarında sürüm etiketi
/// (spec 0008 Req 10); kazanma olayında iş numarası, şablon ve taksit sayısı (spec 0011 Req 12); sonlandırma olayında
/// son ay, <c>YYYY-AA</c> (spec 0034 Req 7).
/// </summary>
public sealed record QuoteEventResponse(
    EventLogType Type,
    QuoteStatus? FromStatus,
    QuoteStatus ToStatus,
    DateOnly? Date,
    LossReason? LossReason,
    string? Revision,
    DateTimeOffset OccurredAt,
    string UserName,
    string? JobNumber,
    AllocationTemplate? Template,
    int? Installments,
    string? EndPeriod
);
