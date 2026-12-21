using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>
/// ADR-0012: kiracı filtresinin DÖRDÜNCÜ dar istisnası (ADR-0006 <see cref="UserCredentialLookup"/>, ADR-0008
/// <see cref="InvitationLookup"/>, ADR-0010 <see cref="QuoteShareLinkLookup"/>). Zamanlanmış haftalık özetin oturumu
/// yoktur; kurum listesi yalnız burada okunur ve yalnız kurum kimliği ile saat dilimi döner (ad, kullanıcı, iş verisi
/// yok). Tek çağrı; mimari test sabitler.
/// </summary>
internal sealed class OrganizationDirectory(ScorecardDbContext dbContext) : IOrganizationDirectory
{
    public async Task<IReadOnlyList<OrganizationSchedule>> ListAsync(
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .Organizations.IgnoreQueryFilters()
            .AsNoTracking()
            .OrderBy(o => o.Id)
            .Select(o => new OrganizationSchedule(o.Id, o.TimeZoneId))
            .ToListAsync(cancellationToken);
}
