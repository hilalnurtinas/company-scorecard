using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Organizations.Rules;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Organizations.Queries.GetAssignees;

/// <summary>
/// Teklif sorumlusu olabilecek kullanıcılar (dört rol okur): kurumun Sahip ve Satış kullanıcıları, ada
/// göre Türkçe alfabe sırası. Yalnız kimlik ve ad; e-posta dönmez (KVKK, spec 0006 R6).
/// </summary>
public sealed record GetAssigneesQuery : IRequest<IReadOnlyList<AssigneeResponse>>, ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

public sealed record AssigneeResponse(Guid Id, string Name);

public sealed class GetAssigneesQueryHandler(
    OrganizationBusinessRules rules,
    IAssigneeLookup assignees
) : IRequestHandler<GetAssigneesQuery, IReadOnlyList<AssigneeResponse>>
{
    public async Task<IReadOnlyList<AssigneeResponse>> Handle(
        GetAssigneesQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var candidates = await assignees.ListEligibleAsync(cancellationToken);
        return [.. candidates.Select(c => new AssigneeResponse(c.Id, c.FullName))];
    }
}
