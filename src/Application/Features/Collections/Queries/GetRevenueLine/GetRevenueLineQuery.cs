using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Collections.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Collections.Queries.GetRevenueLine;

/// <summary>
/// Satır ayrıntısı ve geçmişi (dört rol; spec 0012 Req 5). Satır yok ya da başka kurumun: aynı
/// "bulunamadı" yanıtı (Req 16).
/// </summary>
public sealed record GetRevenueLineQuery(Guid Id)
    : IRequest<RevenueLineDetailResponse>,
        ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

public sealed class GetRevenueLineQueryHandler(
    CollectionBusinessRules rules,
    IRevenueLineRepository lines,
    TimeProvider timeProvider
) : IRequestHandler<GetRevenueLineQuery, RevenueLineDetailResponse>
{
    public async Task<RevenueLineDetailResponse> Handle(
        GetRevenueLineQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var view = rules.EnsureFound(await lines.GetDetailAsync(request.Id, cancellationToken));
        var events = await lines.ListEventsAsync(request.Id, cancellationToken);
        return RevenueLineDetailResponse.From(view, events, OrganizationClock.Today(timeProvider));
    }
}
