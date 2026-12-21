using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Customers;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Expenses;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Notifications;
using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.Persistence.Contexts;

/// <summary>
/// Kiracı filtresi fail-closed'dur: oturumda kurum kimliği yoksa hiçbir satır dönmez; Organization da
/// <c>Id == claim</c> filtresine tabidir (ADR-0006).
/// </summary>
public sealed class ScorecardDbContext(
    DbContextOptions<ScorecardDbContext> options,
    ITenantContext tenantContext
) : DbContext(options)
{
    public DbSet<Organization> Organizations => Set<Organization>();

    public DbSet<User> Users => Set<User>();

    /// <summary>Kullanıcı davetleri (spec 0024).</summary>
    public DbSet<UserInvitation> UserInvitations => Set<UserInvitation>();

    /// <summary>Oturum zincirleri (spec 0039, ADR-0014): yalnız token özetleri.</summary>
    public DbSet<RefreshSession> RefreshSessions => Set<RefreshSession>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Quote> Quotes => Set<Quote>();

    public DbSet<QuoteRevision> QuoteRevisions => Set<QuoteRevision>();

    public DbSet<QuoteCounter> QuoteCounters => Set<QuoteCounter>();

    /// <summary>Müşteri teklif bağlantıları (spec 0029).</summary>
    public DbSet<QuoteShareLink> QuoteShareLinks => Set<QuoteShareLink>();

    /// <summary>Müşteri kararları (spec 0030): salt ekleme, sürüm başına tek.</summary>
    public DbSet<CustomerDecision> CustomerDecisions => Set<CustomerDecision>();

    /// <summary>Salt ekleme olay kaydı (spec 0007).</summary>
    public DbSet<EventLogEntry> EventLog => Set<EventLogEntry>();

    /// <summary>İşler, gelir planı satırları ve iş sayacı (spec 0011).</summary>
    public DbSet<Job> Jobs => Set<Job>();

    public DbSet<RevenueLine> RevenueLines => Set<RevenueLine>();

    public DbSet<JobCounter> JobCounters => Set<JobCounter>();

    /// <summary>Salt ekleme tahsilat geri alma kayıtları (spec 0013).</summary>
    public DbSet<CollectionReversal> CollectionReversals => Set<CollectionReversal>();

    /// <summary>Hedefler ve salt ekleme hedef tarihçesi (spec 0015).</summary>
    public DbSet<Target> Targets => Set<Target>();

    public DbSet<TargetChange> TargetChanges => Set<TargetChange>();

    /// <summary>Gider kategorileri (spec 0019).</summary>
    public DbSet<ExpenseCategory> ExpenseCategories => Set<ExpenseCategory>();

    /// <summary>Giderler (spec 0019).</summary>
    public DbSet<Expense> Expenses => Set<Expense>();

    /// <summary>Aylık tekrar kuralları (spec 0019).</summary>
    public DbSet<ExpenseRecurrence> ExpenseRecurrences => Set<ExpenseRecurrence>();

    /// <summary>Atlanan öneri ayları (spec 0019).</summary>
    public DbSet<ExpenseRecurrenceSkip> ExpenseRecurrenceSkips => Set<ExpenseRecurrenceSkip>();

    /// <summary>Haftalık özet tercihleri (spec 0038): satır yoksa rol varsayılanı.</summary>
    public DbSet<WeeklySummaryPreference> WeeklySummaryPreferences =>
        Set<WeeklySummaryPreference>();

    /// <summary>Haftalık özet gönderim kayıtları (spec 0038): adres, ad ve içerik yok.</summary>
    public DbSet<WeeklySummaryDispatch> WeeklySummaryDispatches => Set<WeeklySummaryDispatch>();

    /// <summary>Global filtreler bu özelliği her sorguda parametre olarak okur.</summary>
    internal Guid? CurrentOrganizationId => tenantContext.OrganizationId;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ScorecardDbContext).Assembly);

        modelBuilder
            .Entity<Organization>()
            .HasQueryFilter(o => CurrentOrganizationId != null && o.Id == CurrentOrganizationId);
        modelBuilder
            .Entity<User>()
            .HasQueryFilter(u =>
                CurrentOrganizationId != null && u.OrganizationId == CurrentOrganizationId
            );
        modelBuilder
            .Entity<UserInvitation>()
            .HasQueryFilter(i =>
                CurrentOrganizationId != null && i.OrganizationId == CurrentOrganizationId
            );
        modelBuilder
            .Entity<RefreshSession>()
            .HasQueryFilter(s =>
                CurrentOrganizationId != null && s.OrganizationId == CurrentOrganizationId
            );
        modelBuilder
            .Entity<Customer>()
            .HasQueryFilter(c =>
                CurrentOrganizationId != null && c.OrganizationId == CurrentOrganizationId
            );
        modelBuilder
            .Entity<Quote>()
            .HasQueryFilter(q =>
                CurrentOrganizationId != null && q.OrganizationId == CurrentOrganizationId
            );
        modelBuilder
            .Entity<QuoteShareLink>()
            .HasQueryFilter(l =>
                CurrentOrganizationId != null && l.OrganizationId == CurrentOrganizationId
            );
        modelBuilder
            .Entity<CustomerDecision>()
            .HasQueryFilter(d =>
                CurrentOrganizationId != null && d.OrganizationId == CurrentOrganizationId
            );
        modelBuilder
            .Entity<QuoteRevision>()
            .HasQueryFilter(r =>
                CurrentOrganizationId != null && r.OrganizationId == CurrentOrganizationId
            );
        modelBuilder
            .Entity<QuoteCounter>()
            .HasQueryFilter(c =>
                CurrentOrganizationId != null && c.OrganizationId == CurrentOrganizationId
            );
        modelBuilder
            .Entity<EventLogEntry>()
            .HasQueryFilter(e =>
                CurrentOrganizationId != null && e.OrganizationId == CurrentOrganizationId
            );
        modelBuilder
            .Entity<Job>()
            .HasQueryFilter(j =>
                CurrentOrganizationId != null && j.OrganizationId == CurrentOrganizationId
            );
        modelBuilder
            .Entity<RevenueLine>()
            .HasQueryFilter(l =>
                CurrentOrganizationId != null && l.OrganizationId == CurrentOrganizationId
            );
        modelBuilder
            .Entity<JobCounter>()
            .HasQueryFilter(c =>
                CurrentOrganizationId != null && c.OrganizationId == CurrentOrganizationId
            );
        modelBuilder
            .Entity<CollectionReversal>()
            .HasQueryFilter(r =>
                CurrentOrganizationId != null && r.OrganizationId == CurrentOrganizationId
            );
        modelBuilder
            .Entity<Target>()
            .HasQueryFilter(t =>
                CurrentOrganizationId != null && t.OrganizationId == CurrentOrganizationId
            );
        modelBuilder
            .Entity<TargetChange>()
            .HasQueryFilter(c =>
                CurrentOrganizationId != null && c.OrganizationId == CurrentOrganizationId
            );
        modelBuilder
            .Entity<ExpenseCategory>()
            .HasQueryFilter(c =>
                CurrentOrganizationId != null && c.OrganizationId == CurrentOrganizationId
            );
        modelBuilder
            .Entity<Expense>()
            .HasQueryFilter(e =>
                CurrentOrganizationId != null && e.OrganizationId == CurrentOrganizationId
            );
        modelBuilder
            .Entity<ExpenseRecurrence>()
            .HasQueryFilter(r =>
                CurrentOrganizationId != null && r.OrganizationId == CurrentOrganizationId
            );
        modelBuilder
            .Entity<ExpenseRecurrenceSkip>()
            .HasQueryFilter(s =>
                CurrentOrganizationId != null && s.OrganizationId == CurrentOrganizationId
            );
        modelBuilder
            .Entity<WeeklySummaryPreference>()
            .HasQueryFilter(p =>
                CurrentOrganizationId != null && p.OrganizationId == CurrentOrganizationId
            );
        modelBuilder
            .Entity<WeeklySummaryDispatch>()
            .HasQueryFilter(d =>
                CurrentOrganizationId != null && d.OrganizationId == CurrentOrganizationId
            );
    }
}
