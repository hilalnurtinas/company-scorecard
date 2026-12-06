using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.Persistence.Repositories;

internal sealed class UserRepository(ScorecardDbContext dbContext) : IUserRepository
{
    public Task<User?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, cancellationToken);
}
