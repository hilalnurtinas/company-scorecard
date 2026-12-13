using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>Müşteri teklif bağlantıları (spec 0029), oturumdaki kurumun kiracı filtresi altında.</summary>
internal sealed class QuoteShareLinkRepository(ScorecardDbContext dbContext)
    : IQuoteShareLinkRepository
{
    public async Task<IReadOnlyList<QuoteShareLink>> ListOpenForQuoteAsync(
        Guid quoteId,
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .QuoteShareLinks.Where(l => l.QuoteId == quoteId && l.RevokedAt == null)
            .OrderByDescending(l => l.CreatedAt)
            .ToListAsync(cancellationToken);

    public Task<QuoteShareLinkView?> FindActiveAsync(
        Guid quoteId,
        DateTimeOffset now,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .QuoteShareLinks.AsNoTracking()
            .Where(l => l.QuoteId == quoteId && l.RevokedAt == null && l.ExpiresAt > now)
            .Join(
                dbContext.Users.AsNoTracking(),
                l => l.CreatedBy,
                u => u.Id,
                (l, u) => new QuoteShareLinkView(l.RevisionNo, l.CreatedAt, l.ExpiresAt, u.FullName)
            )
            .SingleOrDefaultAsync(cancellationToken);

    public void Add(QuoteShareLink link) => dbContext.QuoteShareLinks.Add(link);

    public async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (PersistenceErrors.IsDuplicateOpenShareLink(exception))
        {
            throw QuoteShareConflictException.Concurrency();
        }
    }
}
