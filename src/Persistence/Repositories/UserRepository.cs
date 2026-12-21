using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>Kullanıcılar ve davetler (spec 0024); kiracı filtresi altında.</summary>
internal sealed class UserRepository(ScorecardDbContext dbContext) : IUserRepository
{
    public Task<User?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, cancellationToken);

    public async Task<IReadOnlyList<User>> ListUsersAsync(CancellationToken cancellationToken) =>
        await dbContext.Users.AsNoTracking().ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<UserInvitation>> ListOpenInvitationsAsync(
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .UserInvitations.AsNoTracking()
            .Where(i => i.AcceptedAt == null && i.RevokedAt == null)
            .ToListAsync(cancellationToken);

    public Task<User?> FindUserAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Users.SingleOrDefaultAsync(u => u.Id == id, cancellationToken);

    public Task<UserInvitation?> FindInvitationAsync(
        Guid id,
        CancellationToken cancellationToken
    ) => dbContext.UserInvitations.SingleOrDefaultAsync(i => i.Id == id, cancellationToken);

    public Task<Organization> GetOrganizationAsync(CancellationToken cancellationToken) =>
        dbContext.Organizations.SingleAsync(cancellationToken);

    public Task<int> CountActiveOwnersAsync(CancellationToken cancellationToken) =>
        dbContext.Users.CountAsync(u => u.IsActive && u.Role == UserRole.Owner, cancellationToken);

    public void Add(UserInvitation invitation) => dbContext.UserInvitations.Add(invitation);

    /// <summary>
    /// Spec 0039 Req 6: tek komutla, kiracı filtresi altında; açık transaction'a katılır. Eşzamanlı bir döndürme bu
    /// satır kilidini bekler ve iyimser kilide takılır (zincir iptal edilmiş olarak yeniden okunur).
    /// </summary>
    public Task RevokeRefreshSessionsAsync(
        Guid userId,
        DateTimeOffset now,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .RefreshSessions.Where(s => s.UserId == userId && s.RevokedAt == null)
            .ExecuteUpdateAsync(
                s => s.SetProperty(r => r.RevokedAt, now.ToUniversalTime()),
                cancellationToken
            );

    public async Task SaveAsync(
        CancellationToken cancellationToken,
        params (object Entity, uint Version)[] expectedVersions
    )
    {
        foreach (var (entity, version) in expectedVersions)
        {
            dbContext.Entry(entity).Property("Version").OriginalValue = version;
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw UserConflictException.Concurrency();
        }
    }
}
