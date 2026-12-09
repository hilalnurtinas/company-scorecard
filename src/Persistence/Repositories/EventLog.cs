using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.EventLog;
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

    public async Task<IReadOnlyList<EventLogView>> ListForEntityAsync(
        string entityType,
        Guid entityId,
        CancellationToken cancellationToken
    ) =>
        await (
            from entry in dbContext.EventLog.AsNoTracking()
            join user in dbContext.Users.AsNoTracking() on entry.UserId equals user.Id
            where entry.EntityType == entityType && entry.EntityId == entityId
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
                entry.Installments
            )
        ).ToListAsync(cancellationToken);
}
