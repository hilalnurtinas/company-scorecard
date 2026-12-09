using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Quotes.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Quotes.Queries.GetQuote;

/// <summary>Teklif (dört rol, Req 9). Başka kurumun teklifi "bulunamadı"dır (Req 10).</summary>
public sealed record GetQuoteQuery(Guid Id) : IRequest<QuoteResponse>, ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

public sealed class GetQuoteQueryHandler(
    QuoteBusinessRules rules,
    IQuoteRepository quotes,
    TimeProvider timeProvider
) : IRequestHandler<GetQuoteQuery, QuoteResponse>
{
    public async Task<QuoteResponse> Handle(
        GetQuoteQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var view = rules.EnsureFound(await quotes.GetViewAsync(request.Id, cancellationToken));
        return QuoteResponse.From(view, OrganizationClock.Today(timeProvider));
    }
}
