using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>
/// ADR-0010: müşteri sayfasının içeriği filtre atlamadan okunur — bağlantının kurumuna bağlı ayrı bir bağlam açılır
/// (davet kabulünün deseni, <see cref="InvitationAcceptance"/>); teklif okumaları teklif deposunun kendisiyledir.
/// Salt okunur: hiçbir şey yazılmaz (müşteri kararı <see cref="SharedQuoteDecisionWriter"/> ile ayrı yazılır).
/// </summary>
internal sealed class SharedQuoteReader(DbContextOptions<ScorecardDbContext> options)
    : ISharedQuoteReader
{
    public async Task<SharedQuoteData?> ReadAsync(
        Guid organizationId,
        Guid quoteId,
        CancellationToken cancellationToken
    )
    {
        await using var db = new ScorecardDbContext(
            options,
            new OrganizationTenant(organizationId)
        );
        var organizationName = await db
            .Organizations.AsNoTracking()
            .Where(o => o.Id == organizationId)
            .Select(o => o.Name)
            .SingleOrDefaultAsync(cancellationToken);
        if (organizationName is null)
        {
            return null;
        }

        var quotes = new QuoteRepository(db);
        var quote = await quotes.GetViewAsync(quoteId, cancellationToken);
        var revisions = await quotes.ListRevisionsAsync(quoteId, cancellationToken);
        if (quote is null || revisions is null)
        {
            return null;
        }

        var decisions = await quotes.ListDecisionsAsync(quoteId, cancellationToken);
        return new SharedQuoteData(organizationName, quote, revisions, decisions);
    }

    /// <summary>Yalnız bağlantının kurumunun kiracı bağlamı (oturum yok, kullanıcı yok).</summary>
    private sealed record OrganizationTenant(Guid? OrganizationId) : ITenantContext
    {
        public Guid? UserId => null;
    }
}
