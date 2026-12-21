using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>
/// ADR-0014: kiracı filtresinin BEŞİNCİ dar istisnası (ADR-0006 <see cref="UserCredentialLookup"/>, ADR-0008
/// <see cref="InvitationLookup"/>, ADR-0010 <see cref="QuoteShareLinkLookup"/>, ADR-0012
/// <see cref="OrganizationDirectory"/>). Yenileme ve çıkış isteğinde oturum yoktur; zincir yalnız token özetiyle bulunur
/// ve yalnız zincir kimliği ile kurumu döner. Zincirin kendisi <see cref="RefreshSessionStore"/> ile kurumun filtreli
/// bağlamında okunur. Tek çağrı; mimari test sabitler.
/// </summary>
internal sealed class RefreshSessionLookup(ScorecardDbContext dbContext) : IRefreshSessionLookup
{
    public Task<RefreshSessionKey?> FindByTokenHashAsync(
        string tokenHash,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .RefreshSessions.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(s => s.TokenHash == tokenHash || s.PreviousTokenHash == tokenHash)
            .Select(s => new RefreshSessionKey(s.Id, s.OrganizationId))
            .FirstOrDefaultAsync(cancellationToken);
}
