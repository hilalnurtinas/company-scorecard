using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Collections.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Collections.Queries.GetCollectionSummary;

/// <summary>
/// Özet kartlar (dört rol; spec 0012 Req 4, 10): bu ayın gerçekleşmesi — tahsilat tarihi bu ayda olan
/// tahsilatlar (satırın dönemine değil, BR-9) —, GECİKTİ ve bekleyen satırların toplamı ve sayısı. Süzgeç
/// ve aramadan bağımsız, tüm kurum; "bu ay" kurumun takvimine göre. Toplamlar veritabanında kuruşuyla
/// toplanır, gösterim için kuruşsuz (<c>AwayFromZero</c>) yazılır. Gerçekleşme yalnız buradan okunur;
/// yazan bir yol yoktur (değişmez 1).
/// </summary>
public sealed record GetCollectionSummaryQuery
    : IRequest<CollectionSummaryResponse>,
        ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

/// <summary>Ay <c>YYYY-AA</c>; tutarlar kuruşsuz, değişmez kültür.</summary>
public sealed record CollectionSummaryResponse(
    string Month,
    string CollectedWhole,
    int CollectedCount,
    string OverdueWhole,
    int OverdueCount,
    string PendingWhole,
    int PendingCount
);

public sealed class GetCollectionSummaryQueryHandler(
    CollectionBusinessRules rules,
    IRevenueLineRepository lines,
    TimeProvider timeProvider
) : IRequestHandler<GetCollectionSummaryQuery, CollectionSummaryResponse>
{
    public async Task<CollectionSummaryResponse> Handle(
        GetCollectionSummaryQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var month = Period.FromDate(OrganizationClock.Today(timeProvider));
        var summary = await lines.GetSummaryAsync(month, cancellationToken);
        return new CollectionSummaryResponse(
            month.ToString(),
            CollectionCodes.Whole(summary.CollectedTotal),
            summary.CollectedCount,
            CollectionCodes.Whole(summary.OverdueTotal),
            summary.OverdueCount,
            CollectionCodes.Whole(summary.PendingTotal),
            summary.PendingCount
        );
    }
}
