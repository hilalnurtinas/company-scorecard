using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.Persistence.Repositories;

internal sealed class OrganizationRepository(ScorecardDbContext dbContext) : IOrganizationRepository
{
    public Task<Organization?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext
            .Organizations.AsNoTracking()
            .SingleOrDefaultAsync(o => o.Id == id, cancellationToken);
}
