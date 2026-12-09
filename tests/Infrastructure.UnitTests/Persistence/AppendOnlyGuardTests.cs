using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Persistence.Contexts;
using CompanyScorecard.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace CompanyScorecard.Infrastructure.UnitTests.Persistence;

/// <summary>
/// Spec 0007, AC-6 (plan R1, katman b): kayıt anında değiştirilmiş ya da silinecek olay satırı
/// reddedilir; ekleme geçer. Veritabanına bağlanılmaz: koruyucudan sonra çalışan bir işaret
/// interceptor'ı kaydın koruyucuyu geçtiğini gösterir ve bağlantıdan önce durdurur.
/// </summary>
public sealed class AppendOnlyGuardTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SaveChanges_AddedEntry_PassesGuard()
    {
        await using var context = NewContext();
        context.EventLog.Add(NewEntry());

        await Should.ThrowAsync<ReachedDatabaseException>(() => context.SaveChangesAsync());
        Should.Throw<ReachedDatabaseException>(() => context.SaveChanges());
    }

    [Theory]
    [InlineData("state-modified")]
    [InlineData("property-changed")]
    [InlineData("removed")]
    [InlineData("state-deleted")]
    public async Task SaveChanges_ModifiedOrDeletedEntry_Rejected(string change)
    {
        await using var context = NewContext();
        var entry = NewEntry();
        context.EventLog.Attach(entry);
        switch (change)
        {
            case "state-modified":
                context.Entry(entry).State = EntityState.Modified;
                break;
            case "property-changed":
                // Setter yok; EF'in değer erişimiyle değiştirme bile kayıtta yakalanır.
                context.Entry(entry).Property(e => e.ToStatus).CurrentValue = QuoteStatus.Lost;
                break;
            case "removed":
                context.EventLog.Remove(entry);
                break;
            case "state-deleted":
                context.Entry(entry).State = EntityState.Deleted;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(change));
        }

        var asyncError = await Should.ThrowAsync<InvalidOperationException>(() =>
            context.SaveChangesAsync()
        );
        asyncError.Message.ShouldBe(AppendOnlyGuard.Message);
        var syncError = Should.Throw<InvalidOperationException>(() => context.SaveChanges());
        syncError.Message.ShouldBe(AppendOnlyGuard.Message);
    }

    [Fact]
    public async Task SaveChanges_UnchangedEntryWithOtherChanges_PassesGuard()
    {
        await using var context = NewContext();
        context.EventLog.Attach(NewEntry());
        context.EventLog.Add(NewEntry());

        await Should.ThrowAsync<ReachedDatabaseException>(() => context.SaveChangesAsync());
    }

    private static ScorecardDbContext NewContext()
    {
        var options = new DbContextOptionsBuilder<ScorecardDbContext>()
            .UseNpgsql("Host=unused.invalid;Database=unused")
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(AppendOnlyGuard.Instance, new StopBeforeDatabase())
            .Options;
        return new ScorecardDbContext(options, new NoTenant());
    }

    private static EventLogEntry NewEntry()
    {
        var quote = Quote.Create(
            Guid.CreateVersion7(),
            new QuoteNumber(2026, 1),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            new("Konu", QuoteAmount.Parse("1"), new DateOnly(2026, 12, 6), null, null),
            Now
        );
        return EventLogEntry.QuoteCreated(quote, Guid.CreateVersion7(), Now);
    }

    /// <summary>Koruyucudan sonra kaydedilir: buraya ulaşan kayıt koruyucuyu geçmiştir.</summary>
    private sealed class StopBeforeDatabase : SaveChangesInterceptor
    {
        public override InterceptionResult<int> SavingChanges(
            DbContextEventData eventData,
            InterceptionResult<int> result
        ) => throw new ReachedDatabaseException();

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) => throw new ReachedDatabaseException();
    }

    private sealed class ReachedDatabaseException : Exception;

    private sealed class NoTenant : ITenantContext
    {
        public Guid? OrganizationId => null;

        public Guid? UserId => null;
    }
}
