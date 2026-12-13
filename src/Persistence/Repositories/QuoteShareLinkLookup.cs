using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>
/// ADR-0010: kiracı filtresinin ÜÇÜNCÜ dar istisnası (ADR-0006 <see cref="UserCredentialLookup"/>, ADR-0008
/// <see cref="InvitationLookup"/>). Müşteri sayfası oturumsuz açılır; kurum yalnız bağlantı özetinden bulunur. Yalnız
/// en az alanlar döner; içerik burada okunmaz (<see cref="SharedQuoteReader"/> kurumun filtreli bağlamıyla okur).
/// Tek çağrı; mimari test sabitler.
/// </summary>
internal sealed class QuoteShareLinkLookup(ScorecardDbContext dbContext) : IQuoteShareLinkLookup
{
    public Task<QuoteShareLinkCredential?> FindByTokenHashAsync(
        string tokenHash,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .QuoteShareLinks.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(l => l.TokenHash == tokenHash)
            .Select(l => new QuoteShareLinkCredential(
                l.Id,
                l.OrganizationId,
                l.QuoteId,
                l.RevisionNo,
                l.ExpiresAt,
                l.RevokedAt
            ))
            .SingleOrDefaultAsync(cancellationToken);
}
