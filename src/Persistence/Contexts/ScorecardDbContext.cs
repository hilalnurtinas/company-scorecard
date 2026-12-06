using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Customers;
using CompanyScorecard.Domain.Organizations;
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

    public DbSet<Customer> Customers => Set<Customer>();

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
            .Entity<Customer>()
            .HasQueryFilter(c =>
                CurrentOrganizationId != null && c.OrganizationId == CurrentOrganizationId
            );
    }
}
