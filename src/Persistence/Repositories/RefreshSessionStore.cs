using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>
/// Oturum zincirlerinin yazımı (spec 0039, ADR-0014): filtre atlanmaz. Kurum girişte kullanıcı kaydından, yenileme ve
/// çıkışta <see cref="RefreshSessionLookup"/> ile token özetinden bulunur; yazım o kuruma bağlı ayrı bir bağlamla yapılır
/// (<see cref="InvitationAcceptance"/> deseni). Hiçbir şey loglanmaz.
/// </summary>
internal sealed class RefreshSessionStore(DbContextOptions<ScorecardDbContext> options)
    : IRefreshSessionStore
{
    public async Task AddAsync(RefreshSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        await using var db = new ScorecardDbContext(
            options,
            new OrganizationTenant(session.OrganizationId)
        );
        db.RefreshSessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);
    }

    public IRefreshSessionScope Open(Guid organizationId)
    {
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("Kurum kimliği boş olamaz.", nameof(organizationId));
        }

        return new Scope(new ScorecardDbContext(options, new OrganizationTenant(organizationId)));
    }

    private sealed class Scope(ScorecardDbContext db) : IRefreshSessionScope
    {
        public Task<RefreshSession?> FindAsync(Guid chainId, CancellationToken cancellationToken) =>
            db.RefreshSessions.SingleOrDefaultAsync(s => s.Id == chainId, cancellationToken);

        public Task<UserCredential?> FindUserAsync(
            Guid userId,
            CancellationToken cancellationToken
        ) =>
            db
                .Users.AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => new UserCredential(
                    u.Id,
                    u.OrganizationId,
                    string.Empty,
                    u.Role,
                    u.FullName,
                    u.IsActive,
                    u.SessionVersion
                ))
                .SingleOrDefaultAsync(cancellationToken);

        public async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
        {
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return true;
            }
            catch (DbUpdateConcurrencyException)
            {
                return false;
            }
        }

        public ValueTask DisposeAsync() => db.DisposeAsync();
    }

    /// <summary>Yalnız zincirin kurumunun kiracı bağlamı (oturum yok, kullanıcı yok).</summary>
    private sealed record OrganizationTenant(Guid? OrganizationId) : ITenantContext
    {
        public Guid? UserId => null;
    }
}
