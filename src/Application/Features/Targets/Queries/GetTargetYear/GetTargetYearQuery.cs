using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Targets.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Targets.Queries.GetTargetYear;

/// <summary>
/// Yılın hedef tablosu (dört rol; spec 0015 Req 1–5): 12 ay, 4 çeyrek ve yıl; roll-up ve gerçekleşme sunucuda
/// hesaplanır. Yıl yoksa bu yıl (kurumun takvimi); yalnız geçen, bu ve gelecek yıl — aksi 404. Kurum
/// kimliği taşımaz (yasak 6).
/// </summary>
public sealed record GetTargetYearQuery(int? Year) : IRequest<TargetYearResponse>, ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

public sealed class GetTargetYearQueryHandler(
    TargetBusinessRules rules,
    ITargetRepository targets,
    TimeProvider timeProvider
) : IRequestHandler<GetTargetYearQuery, TargetYearResponse>
{
    public async Task<TargetYearResponse> Handle(
        GetTargetYearQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var today = OrganizationClock.Today(timeProvider);
        var year = request.Year ?? today.Year;
        rules.EnsureSelectableYear(year, today);
        var data = await targets.GetYearAsync(year, cancellationToken);
        return TargetSheet.Year(year, data, today);
    }
}
