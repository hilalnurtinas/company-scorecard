using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Organizations.Rules;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Organizations.Queries.GetCurrentOrganization;

/// <summary>
/// Oturumdaki kullanıcının kurumu ve kendisi. Sorgu kurum kimliği taşımaz (yasak 6): kurum yalnız
/// oturumdan gelir.
/// </summary>
public sealed record GetCurrentOrganizationQuery
    : IRequest<CurrentOrganizationResponse>,
        ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

public sealed record CurrentOrganizationResponse(
    string OrganizationName,
    string UserName,
    string Role
);

public sealed class GetCurrentOrganizationQueryHandler(
    OrganizationBusinessRules rules,
    IOrganizationRepository organizations,
    IUserRepository users
) : IRequestHandler<GetCurrentOrganizationQuery, CurrentOrganizationResponse>
{
    public async Task<CurrentOrganizationResponse> Handle(
        GetCurrentOrganizationQuery request,
        CancellationToken cancellationToken
    )
    {
        var session = rules.EnsureSession();
        var organization = rules.EnsureFound(
            await organizations.GetAsync(session.OrganizationId, cancellationToken)
        );
        var user = rules.EnsureFound(await users.GetAsync(session.UserId, cancellationToken));
        return new CurrentOrganizationResponse(
            organization.Name,
            user.FullName,
            user.Role.ToName()
        );
    }
}
