using CompanyScorecard.Application.Common.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CompanyScorecard.Persistence.Contexts;

/// <summary>Yalnız <c>dotnet ef migrations</c> için; veritabanına bağlanmaz, gizli bilgi içermez.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<ScorecardDbContext>
{
    public ScorecardDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ScorecardDbContext>();
        PersistenceServiceRegistration.Configure(options, "Host=localhost;Database=design_time");
        return new ScorecardDbContext(options.Options, new NoTenant());
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? OrganizationId => null;

        public Guid? UserId => null;
    }
}
