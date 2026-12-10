using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Targets.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Targets.Queries.GetTargetDetail;

/// <summary>
/// Ay ya da çeyrek paneli (dört rol; spec 0015 Req 6, 8, 9): dönem, iki yılın gerçekleşmesi, mevcut hedef
/// (çeyrekte elle hedef, ay toplamı ve fark), geçmiş dönem işareti ve tarihçe (oluş sırasıyla). Yıl seçilebilir
/// aralık dışında ya da dönem geçersizse 404.
/// </summary>
public sealed record GetTargetDetailQuery(int Year, TargetScope Scope, int Index)
    : IRequest<TargetDetailResponse>,
        ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

public sealed class GetTargetDetailQueryHandler(
    TargetBusinessRules rules,
    ITargetRepository targets,
    TimeProvider timeProvider
) : IRequestHandler<GetTargetDetailQuery, TargetDetailResponse>
{
    public async Task<TargetDetailResponse> Handle(
        GetTargetDetailQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var today = OrganizationClock.Today(timeProvider);
        rules.EnsureSelectableYear(request.Year, today);
        rules.EnsurePeriod(request.Year, request.Scope, request.Index);
        return await TargetSheet.DetailAsync(
            targets,
            request.Year,
            request.Scope,
            request.Index,
            today,
            cancellationToken
        );
    }
}
