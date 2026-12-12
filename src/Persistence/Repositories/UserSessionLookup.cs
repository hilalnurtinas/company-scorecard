using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>Spec 0024 Req 8: birincil anahtarla tek satır, kiracı filtresi altında.</summary>
internal sealed class UserSessionLookup(ScorecardDbContext dbContext) : IUserSessionLookup
{
    public Task<UserSessionState?> FindAsync(Guid userId, CancellationToken cancellationToken) =>
        dbContext
            .Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new UserSessionState(u.SessionVersion, u.IsActive))
            .SingleOrDefaultAsync(cancellationToken);
}
