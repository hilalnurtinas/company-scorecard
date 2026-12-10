using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.Persistence.Contexts;
using CompanyScorecard.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace CompanyScorecard.Infrastructure.UnitTests.Persistence;

/// <summary>
/// Spec 0007, AC-6 (plan R1, katman b): kayıt anında değiştirilmiş ya da silinecek olay satırı
/// reddedilir; ekleme geçer. Veritabanına bağlanılmaz: koruyucudan sonra çalışan bir işaret
/// interceptor'ı kaydın koruyucuyu geçtiğini gösterir ve bağlantıdan önce durdurur. Spec 0013: geri alma
/// kaydı için aynı kural. Spec 0015: hedef tarihçesi için aynı kural; hedefin kendisi değiştirilebilir.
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

    /// <summary>
    /// Spec 0008, AC-6 (plan R1, katman b): gönderilmiş sürümün değişikliği ve her sürüm silmesi kayıtta
    /// reddedilir.
    /// </summary>
    [Theory]
    [InlineData("sent-property-changed")]
    [InlineData("sent-state-modified")]
    [InlineData("sent-removed")]
    [InlineData("draft-removed")]
    [InlineData("draft-state-deleted")]
    public async Task SaveChanges_SentRevisionModifiedOrAnyRevisionDeleted_Rejected(string change)
    {
        await using var context = NewContext();
        var quote = NewQuote();
        quote.Send(new DateOnly(2026, 12, 6), Now);
        var sent = quote.CurrentRevision;
        var draft = Draft(NewQuote());
        context.Attach(sent);
        context.Attach(draft);
        switch (change)
        {
            case "sent-property-changed":
                context.Entry(sent).Property(r => r.Amount).CurrentValue = 2m;
                break;
            case "sent-state-modified":
                context.Entry(sent).State = EntityState.Modified;
                break;
            case "sent-removed":
                context.Remove(sent);
                break;
            case "draft-removed":
                context.Remove(draft);
                break;
            case "draft-state-deleted":
                context.Entry(draft).State = EntityState.Deleted;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(change));
        }

        var asyncError = await Should.ThrowAsync<InvalidOperationException>(() =>
            context.SaveChangesAsync()
        );
        asyncError.Message.ShouldBe(AppendOnlyGuard.RevisionMessage);
        var syncError = Should.Throw<InvalidOperationException>(() => context.SaveChanges());
        syncError.Message.ShouldBe(AppendOnlyGuard.RevisionMessage);
    }

    /// <summary>Taslak sürümün düzenlenmesi, gönderilmesi ve yeni sürüm eklenmesi koruyucuyu geçer.</summary>
    [Theory]
    [InlineData("draft-edited")]
    [InlineData("draft-sent")]
    [InlineData("revision-added")]
    public async Task SaveChanges_DraftRevisionChangeOrNewRevision_PassesGuard(string change)
    {
        await using var context = NewContext();
        var quote = NewQuote();
        quote.Send(new DateOnly(2026, 12, 6), Now);
        context.Attach(quote);
        switch (change)
        {
            case "draft-edited":
                quote.OpenRevision(new DateOnly(2026, 12, 6), Now);
                context.ChangeTracker.AcceptAllChanges();
                quote.UpdateRevision(
                    new("Yeni", QuoteAmount.Parse("2"), new DateOnly(2026, 12, 6), null, null),
                    Now
                );
                break;
            case "draft-sent":
                quote.OpenRevision(new DateOnly(2026, 12, 6), Now);
                context.ChangeTracker.AcceptAllChanges();
                quote.SendRevision(new DateOnly(2026, 12, 6), Now);
                break;
            case "revision-added":
                quote.OpenRevision(new DateOnly(2026, 12, 6), Now);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(change));
        }

        await Should.ThrowAsync<ReachedDatabaseException>(() => context.SaveChangesAsync());
    }

    /// <summary>
    /// Spec 0013, AC-5 (plan R3, katman b): geri alma kaydı değiştirilemez ve silinemez; yeni kayıt geçer.
    /// </summary>
    [Theory]
    [InlineData("state-modified")]
    [InlineData("property-changed")]
    [InlineData("removed")]
    [InlineData("state-deleted")]
    public async Task SaveChanges_ModifiedOrDeletedReversal_Rejected(string change)
    {
        await using var context = NewContext();
        var reversal = NewReversal();
        context.Attach(reversal);
        switch (change)
        {
            case "state-modified":
                context.Entry(reversal).State = EntityState.Modified;
                break;
            case "property-changed":
                // Setter yok; EF'in değer erişimiyle değiştirme bile kayıtta yakalanır.
                context.Entry(reversal).Property(r => r.Reason).CurrentValue = "Değişti";
                break;
            case "removed":
                context.Remove(reversal);
                break;
            case "state-deleted":
                context.Entry(reversal).State = EntityState.Deleted;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(change));
        }

        var asyncError = await Should.ThrowAsync<InvalidOperationException>(() =>
            context.SaveChangesAsync()
        );
        asyncError.Message.ShouldBe(AppendOnlyGuard.ReversalMessage);
        var syncError = Should.Throw<InvalidOperationException>(() => context.SaveChanges());
        syncError.Message.ShouldBe(AppendOnlyGuard.ReversalMessage);
    }

    [Fact]
    public async Task SaveChanges_AddedReversal_PassesGuard()
    {
        await using var context = NewContext();
        context.Attach(NewReversal());
        context.CollectionReversals.Add(NewReversal());

        await Should.ThrowAsync<ReachedDatabaseException>(() => context.SaveChangesAsync());
        Should.Throw<ReachedDatabaseException>(() => context.SaveChanges());
    }

    /// <summary>
    /// Spec 0015, AC-5 (plan R3, katman b): hedef tarihçesi satırı değiştirilemez ve silinemez; yeni satır ve
    /// hedefin değişmesi geçer.
    /// </summary>
    [Theory]
    [InlineData("state-modified")]
    [InlineData("property-changed")]
    [InlineData("removed")]
    [InlineData("state-deleted")]
    public async Task SaveChanges_ModifiedOrDeletedTargetChange_Rejected(string change)
    {
        await using var context = NewContext();
        var (_, history) = NewTargetChange();
        context.Attach(history);
        switch (change)
        {
            case "state-modified":
                context.Entry(history).State = EntityState.Modified;
                break;
            case "property-changed":
                // Setter yok; EF'in değer erişimiyle değiştirme bile kayıtta yakalanır.
                context.Entry(history).Property(c => c.Amount).CurrentValue = 1m;
                break;
            case "removed":
                context.Remove(history);
                break;
            case "state-deleted":
                context.Entry(history).State = EntityState.Deleted;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(change));
        }

        var asyncError = await Should.ThrowAsync<InvalidOperationException>(() =>
            context.SaveChangesAsync()
        );
        asyncError.Message.ShouldBe(AppendOnlyGuard.TargetHistoryMessage);
        var syncError = Should.Throw<InvalidOperationException>(() => context.SaveChanges());
        syncError.Message.ShouldBe(AppendOnlyGuard.TargetHistoryMessage);
    }

    [Fact]
    public async Task SaveChanges_AddedTargetChangeOrChangedTarget_PassesGuard()
    {
        await using var context = NewContext();
        var (target, history) = NewTargetChange();
        context.Attach(target);
        context.Attach(history);
        var next = target.Set(
            TargetAmount.TryParse("400.000", out var amount, out _) ? amount : default,
            Guid.CreateVersion7(),
            new DateOnly(2026, 12, 6),
            Now
        )!;
        context.TargetChanges.Add(next);
        context.Entry(target).State.ShouldBe(EntityState.Modified);

        await Should.ThrowAsync<ReachedDatabaseException>(() => context.SaveChangesAsync());
        Should.Throw<ReachedDatabaseException>(() => context.SaveChanges());
    }

    private static (Target Target, TargetChange Change) NewTargetChange()
    {
        var target = Target.New(Guid.CreateVersion7(), 2026, TargetScope.Month, 11, Now);
        TargetAmount.TryParse("450.000", out var amount, out _).ShouldBeTrue();
        var change = target.Set(amount, Guid.CreateVersion7(), new DateOnly(2026, 11, 6), Now)!;
        return (target, change);
    }

    private static CollectionReversal NewReversal()
    {
        var job = Job.OpenFromQuote(
            Guid.CreateVersion7(),
            new JobNumber(1),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            300m,
            new DateOnly(2026, 11, 5),
            AllocationTemplate.OneTime,
            null,
            new Period(2026, 12),
            Now
        );
        var line = job.Lines[0];
        var userId = Guid.CreateVersion7();
        var today = new DateOnly(2026, 12, 6);
        line.Collect(line.Amount, today, null, userId, Now, today, new DateOnly(2026, 11, 5));
        return line.ReverseCollection("Yanlış satır", userId, Now);
    }

    private static Quote NewQuote() =>
        Quote.Create(
            Guid.CreateVersion7(),
            new QuoteNumber(2026, 1),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            new("Konu", QuoteAmount.Parse("1"), new DateOnly(2026, 12, 6), null, null),
            Now
        );

    private static QuoteRevision Draft(Quote quote) => quote.CurrentRevision;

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
