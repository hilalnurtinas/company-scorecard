using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>
/// ADR-0006: kiracı filtresinin TEK istisnası. Girişte kullanıcının kurumu henüz bilinmediği için
/// e-postayla kurumlar arası arama yapılır. Yalnız parola doğrulaması için gereken alanlar döner.
/// Bu dosya dışında <c>IgnoreQueryFilters</c> kullanılamaz (mimari test).
/// </summary>
internal sealed class UserCredentialLookup(ScorecardDbContext dbContext) : IUserCredentialLookup
{
    public Task<UserCredential?> FindByEmailAsync(
        string email,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .Users.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(u => u.Email == email)
            .Select(u => new UserCredential(
                u.Id,
                u.OrganizationId,
                u.PasswordHash,
                u.Role,
                u.FullName,
                u.IsActive,
                u.SessionVersion
            ))
            .SingleOrDefaultAsync(cancellationToken);
}
