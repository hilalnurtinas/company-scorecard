using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Persistence.Configurations;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>
/// ADR-0010 (spec 0030 güncellemesi): müşteri kararının yazımı filtre atlamaz. Kurum,
/// <see cref="QuoteShareLinkLookup"/> ile bağlantıdan bulunur; yazım o kuruma bağlı ayrı bir bağlamla yapılır
/// (<see cref="InvitationAcceptance"/> deseni). Karar ve kullanıcısız olay tek kayıtta yazılır. Eşzamanlı ikinci karar
/// tekil indekse, eşzamanlı bir durum geçişi ekleme öncesi teklif denetimine takılır (plan 0030 R2). İletiler girilen
/// değerleri içermez; hiçbir şey loglanmaz.
/// </summary>
internal sealed class SharedQuoteDecisionWriter(DbContextOptions<ScorecardDbContext> options)
    : ISharedQuoteDecisionWriter
{
    public async Task<SharedQuoteDecisionWriteResult> WriteAsync(
        CustomerDecision decision,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(decision);
        await using var db = new ScorecardDbContext(
            options,
            new OrganizationTenant(decision.OrganizationId)
        );
        db.CustomerDecisions.Add(decision);
        db.EventLog.Add(EventLogEntry.CustomerDecided(decision));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return SharedQuoteDecisionWriteResult.Written;
        }
        catch (DbUpdateException exception) when (IsOnePerRevisionViolation(exception))
        {
            return SharedQuoteDecisionWriteResult.AlreadyDecided;
        }
        catch (DbUpdateException exception) when (IsQuoteNotOpen(exception))
        {
            return SharedQuoteDecisionWriteResult.QuoteNotOpen;
        }
    }

    private static bool IsOnePerRevisionViolation(DbUpdateException exception) =>
        exception.InnerException
            is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: CustomerDecisionConfiguration.OnePerRevisionIndexName,
            };

    private static bool IsQuoteNotOpen(DbUpdateException exception) =>
        exception.InnerException
            is PostgresException { SqlState: CustomerDecisionConfiguration.QuoteNotOpenSqlState };

    /// <summary>Yalnız bağlantının kurumunun kiracı bağlamı (oturum yok, kullanıcı yok).</summary>
    private sealed record OrganizationTenant(Guid? OrganizationId) : ITenantContext
    {
        public Guid? UserId => null;
    }
}
