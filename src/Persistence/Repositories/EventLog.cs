using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>
/// Olay kaydı (spec 0007): yalnız ekleme ve okuma. <see cref="Append"/> satırı bağlama alır; durumu
/// değiştiren kaydın <c>SaveChanges</c>'i ikisini tek transaction'da yazar. Okuma kiracı filtrelidir
/// (olay ve kullanıcı); kullanıcının yalnız adı alınır (e-posta yok, KVKK).
/// </summary>
internal sealed class EventLog(ScorecardDbContext dbContext) : IEventLog
{
    public void Append(EventLogEntry entry) => dbContext.EventLog.Add(entry);

    public async Task<IReadOnlyList<EventLogView>> ListForQuoteAsync(
        Guid quoteId,
        CancellationToken cancellationToken
    )
    {
        var quoteEvents = await (
            from entry in dbContext.EventLog.AsNoTracking()
            join user in dbContext.Users.AsNoTracking() on entry.UserId equals user.Id
            where entry.EntityType == EventLogEntry.QuoteEntityType && entry.EntityId == quoteId
            orderby entry.OccurredAt, entry.Sequence
            select new EventLogView(
                entry.Type,
                entry.FromStatus,
                entry.ToStatus!.Value,
                entry.Date,
                entry.LossReason,
                entry.RevisionNo,
                entry.OccurredAt,
                user.FullName,
                entry.JobNumber,
                entry.AllocationTemplate,
                entry.Installments,
                null
            )
        ).ToListAsync(cancellationToken);

        // Spec 0031 Req 11 (plan R6): teklifin işinin geçiş olayları (varlık iş, ilgili varlık teklif). Teklif KAZANILDI
        // kalır (G2); gerekçe olayda yoktur. Spec 0034: sonlandırma olayı son ayıyla.
        var jobEvents = await (
            from entry in dbContext.EventLog.AsNoTracking()
            join user in dbContext.Users.AsNoTracking() on entry.UserId equals user.Id
            where
                entry.EntityType == EventLogEntry.JobEntityType && entry.RelatedEntityId == quoteId
            orderby entry.OccurredAt, entry.Sequence
            select new EventLogView(
                entry.Type,
                QuoteStatus.Won,
                QuoteStatus.Won,
                null,
                null,
                null,
                entry.OccurredAt,
                user.FullName,
                entry.JobNumber,
                null,
                null,
                entry.EndPeriod
            )
        ).ToListAsync(cancellationToken);
        quoteEvents = [.. quoteEvents.Concat(jobEvents).OrderBy(view => view.OccurredAt)];

        // Spec 0030 (plan A-3): müşteri kararı olayları kullanıcısızdır; aktör "Müşteri bağlantısı", durum GÖNDERİLDİ
        // (karar yalnız GÖNDERİLDİ teklife verilir). Ad ve gerekçe olayda yoktur.
        var decisionEvents = await dbContext
            .EventLog.AsNoTracking()
            .Where(e =>
                e.EntityType == EventLogEntry.CustomerDecisionEntityType
                && e.RelatedEntityId == quoteId
            )
            .Select(e => new
            {
                e.Type,
                e.RevisionNo,
                e.OccurredAt,
            })
            .OrderBy(e => e.OccurredAt)
            .ToListAsync(cancellationToken);
        if (decisionEvents.Count == 0)
        {
            return quoteEvents;
        }

        // Kararlı sıralama: aynı andaki teklif olaylarının kendi sırası korunur.
        return
        [
            .. quoteEvents
                .Concat(
                    decisionEvents.Select(e => new EventLogView(
                        e.Type,
                        QuoteStatus.Sent,
                        QuoteStatus.Sent,
                        null,
                        null,
                        e.RevisionNo,
                        e.OccurredAt,
                        CustomerDecisionActorName,
                        null,
                        null,
                        null,
                        null
                    ))
                )
                .OrderBy(view => view.OccurredAt),
        ];
    }

    /// <summary>Müşteri kararı olayının aktörü (spec 0030 Req 6): kullanıcı adı yerine.</summary>
    public const string CustomerDecisionActorName = "Müşteri bağlantısı";
}
