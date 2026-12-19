using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Notifications;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>
/// Haftalık özetin tercih ve gönderim kaydı erişimi (spec 0038). Kiracı bağlamlı metotlar istek ya da sistem kapsamının
/// bağlamını kullanır; filtre atlanmaz, ham SQL yok. Kapatma bağlantısı metotları bağlantının kurumuna bağlı ayrı bir
/// bağlam açar (<see cref="SharedQuoteReader"/> deseni, ADR-0010; plan R7). Adres yalnız okunur, hiçbir yere yazılmaz.
/// </summary>
internal sealed class WeeklySummaryStore(
    ScorecardDbContext dbContext,
    DbContextOptions<ScorecardDbContext> options
) : IWeeklySummaryStore
{
    public Task<WeeklySummaryUserView?> GetUserAsync(
        Guid userId,
        CancellationToken cancellationToken
    ) =>
        Users(dbContext)
            .Where(u => u.UserId == userId)
            .Select(u => new WeeklySummaryUserView(u.UserId, u.Email, u.Role, u.Preference))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task SetPreferenceAsync(
        Guid userId,
        bool enabled,
        DateTimeOffset now,
        CancellationToken cancellationToken
    ) => await SetAsync(dbContext, userId, enabled, now, cancellationToken);

    public async Task<IReadOnlyList<WeeklySummaryUserView>> ListActiveUsersAsync(
        CancellationToken cancellationToken
    ) =>
        await Users(dbContext)
            .Where(u => u.Active)
            .Select(u => new WeeklySummaryUserView(u.UserId, u.Email, u.Role, u.Preference))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<WeeklySummaryDispatch>> ListDispatchesAsync(
        DateOnly weekStart,
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .WeeklySummaryDispatches.Where(d => d.WeekStart == weekStart)
            .ToListAsync(cancellationToken);

    public async Task<bool> TryAddDispatchAsync(
        WeeklySummaryDispatch dispatch,
        CancellationToken cancellationToken
    )
    {
        dbContext.WeeklySummaryDispatches.Add(dispatch);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (PersistenceErrors.IsDuplicateDispatch(exception))
        {
            // Başka süreç (yeniden başlatma, ikinci sunucu) bu kişiyi bu hafta için almış.
            dbContext.Entry(dispatch).State = EntityState.Detached;
            return false;
        }
    }

    public async Task<bool> TrySaveDispatchAsync(
        WeeklySummaryDispatch dispatch,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            dbContext.Entry(dispatch).State = EntityState.Detached;
            return false;
        }
    }

    public async Task<WeeklySummaryLinkTarget?> FindForLinkAsync(
        Guid organizationId,
        Guid userId,
        CancellationToken cancellationToken
    )
    {
        await using var db = new ScorecardDbContext(options, new LinkTenant(organizationId));
        var organizationName = await db
            .Organizations.AsNoTracking()
            .Where(o => o.Id == organizationId)
            .Select(o => o.Name)
            .SingleOrDefaultAsync(cancellationToken);
        var email = await db
            .Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.Email)
            .SingleOrDefaultAsync(cancellationToken);
        return organizationName is null || email is null
            ? null
            : new WeeklySummaryLinkTarget(organizationName, email);
    }

    public async Task<bool> DisableForLinkAsync(
        Guid organizationId,
        Guid userId,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        await using var db = new ScorecardDbContext(options, new LinkTenant(organizationId));
        if (!await db.Users.AsNoTracking().AnyAsync(u => u.Id == userId, cancellationToken))
        {
            return false;
        }

        await SetAsync(db, userId, false, now, cancellationToken);
        return true;
    }

    /// <summary>Tercihi yazar; eşzamanlı ilk ekleme tekil anahtara takılırsa var olan satır güncellenir.</summary>
    private static async Task SetAsync(
        ScorecardDbContext db,
        Guid userId,
        bool enabled,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var organizationId = db.CurrentOrganizationId
            ?? throw new InvalidOperationException("Kiracı bağlamı yok.");
        var preference = await db.WeeklySummaryPreferences.SingleOrDefaultAsync(
            p => p.UserId == userId,
            cancellationToken
        );
        if (preference is not null)
        {
            preference.Set(enabled, now);
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        preference = WeeklySummaryPreference.Create(organizationId, userId, enabled, now);
        db.WeeklySummaryPreferences.Add(preference);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (PersistenceErrors.IsUniqueViolation(exception))
        {
            db.Entry(preference).State = EntityState.Detached;
            await db
                .WeeklySummaryPreferences.Where(p => p.UserId == userId)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(p => p.Enabled, enabled).SetProperty(p => p.UpdatedAt, now),
                    cancellationToken
                );
        }
    }

    private static IQueryable<UserRow> Users(ScorecardDbContext db) =>
        from u in db.Users.AsNoTracking()
        from p in db
            .WeeklySummaryPreferences.AsNoTracking()
            .Where(p => p.UserId == u.Id)
            .DefaultIfEmpty()
        select new UserRow(u.Id, u.Email, u.Role, u.IsActive, p == null ? null : p.Enabled);

    private sealed record UserRow(
        Guid UserId,
        string Email,
        Domain.Users.UserRole Role,
        bool Active,
        bool? Preference
    );

    /// <summary>Yalnız bağlantının kurumunun kiracı bağlamı (oturum yok, kullanıcı yok).</summary>
    private sealed record LinkTenant(Guid? OrganizationId) : ITenantContext
    {
        public Guid? UserId => null;
    }
}
