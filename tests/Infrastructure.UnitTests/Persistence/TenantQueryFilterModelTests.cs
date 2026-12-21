using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Expenses;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Notifications;
using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.Infrastructure.UnitTests.Persistence;

/// <summary>
/// Hassas alan 1 (ADR-0006): kiracıya ait her varlık ve Organization global query filter taşır.
/// Model veritabanına bağlanmadan kurulur (bağlantı hiç açılmaz).
/// </summary>
public sealed class TenantQueryFilterModelTests
{
    [Fact]
    public void Model_EveryTenantOwnedEntity_HasQueryFilter()
    {
        var options = new DbContextOptionsBuilder<ScorecardDbContext>()
            .UseNpgsql("Host=unused.invalid;Database=unused")
            .Options;
        using var context = new ScorecardDbContext(options, new NoTenant());

        var guarded = context
            .Model.GetEntityTypes()
            .Where(e =>
                typeof(ITenantOwned).IsAssignableFrom(e.ClrType)
                || e.ClrType == typeof(Organization)
            )
            .ToList();

        guarded.Select(e => e.ClrType).ShouldContain(typeof(Organization));

        // Spec 0013: geri alma kaydı kiracıya aittir (gerekçe başka kurumdan okunamaz).
        guarded.Select(e => e.ClrType).ShouldContain(typeof(CollectionReversal));

        // Spec 0015: hedef ve hedef tarihçesi kiracıya aittir.
        guarded.Select(e => e.ClrType).ShouldContain(typeof(Target));
        guarded.Select(e => e.ClrType).ShouldContain(typeof(TargetChange));
        guarded.Select(e => e.ClrType).ShouldContain(typeof(ExpenseCategory));
        guarded.Select(e => e.ClrType).ShouldContain(typeof(Expense));
        guarded.Select(e => e.ClrType).ShouldContain(typeof(ExpenseRecurrence));
        guarded.Select(e => e.ClrType).ShouldContain(typeof(ExpenseRecurrenceSkip));

        // Spec 0038: haftalık özet tercihi ve gönderim kaydı kiracıya aittir.
        guarded.Select(e => e.ClrType).ShouldContain(typeof(WeeklySummaryPreference));
        guarded.Select(e => e.ClrType).ShouldContain(typeof(WeeklySummaryDispatch));
        guarded.Count.ShouldBeGreaterThan(1, "en az bir ITenantOwned varlık beklenir");
        foreach (var entityType in guarded)
        {
            entityType
                .GetDeclaredQueryFilters()
                .ShouldNotBeEmpty($"{entityType.ClrType.Name} kiracı filtresi taşımalı");
        }
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? OrganizationId => null;

        public Guid? UserId => null;
    }
}
