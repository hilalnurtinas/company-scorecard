using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Quotes.Rules;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Quotes.Queries.GetQuoteHistory;

/// <summary>
/// Teklifin olay kaydı, eskiden yeniye (dört rol; spec 0007 Req 8, 12). Başka kurumun teklifi
/// "bulunamadı"dır (Req 13). Açıklama metni yoktur (Req 7).
/// </summary>
public sealed record GetQuoteHistoryQuery(Guid Id)
    : IRequest<IReadOnlyList<EventLogView>>,
        ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

public sealed class GetQuoteHistoryQueryHandler(
    QuoteBusinessRules rules,
    IQuoteRepository quotes,
    IEventLog eventLog
) : IRequestHandler<GetQuoteHistoryQuery, IReadOnlyList<EventLogView>>
{
    public async Task<IReadOnlyList<EventLogView>> Handle(
        GetQuoteHistoryQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        rules.EnsureFound(await quotes.GetViewAsync(request.Id, cancellationToken));
        return await eventLog.ListForEntityAsync(
            EventLogEntry.QuoteEntityType,
            request.Id,
            cancellationToken
        );
    }
}
