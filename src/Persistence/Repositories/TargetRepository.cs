using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.Persistence.Configurations;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>
/// Hedefler (Targets; spec 0015). Her sorgu — hedef, tarihçe, kullanıcı ve gelir planı satırları — kiracı
/// filtresinden geçer; filtre atlanmaz, ham SQL yok (plan R2). Aylık gerçekleşme veritabanında, LINQ
/// gruplamasıyla toplanır: TAHSİL EDİLDİ satırlar, tahsilat tarihinin yılı ve ayı (BR-9); geri alınmış
/// tahsilat satırı BEKLİYOR'dur, sayılmaz (spec 0013). Gelir planı satırları yalnız okunur (değişmez 1).
/// Tarihçe yalnız eklenir. Kayıt <c>xmin</c> sürüm denetimlidir; aynı dönemin eşzamanlı ilk konması benzersiz
/// indeks ihlaliyle (<c>23505</c>) reddedilir — ikisi de <see cref="TargetConcurrencyConflictException"/>
/// olur (plan R5). Açık bir zincir transaction'ı varsa ona katılır.
/// </summary>
internal sealed class TargetRepository(ScorecardDbContext dbContext) : ITargetRepository
{
    public async Task<TargetYearData> GetYearAsync(int year, CancellationToken cancellationToken)
    {
        var targets = await dbContext
            .Targets.AsNoTracking()
            .Where(t => t.Year == year)
            .OrderBy(t => t.Scope)
            .ThenBy(t => t.Index)
            .Select(t => new TargetView(t.Id, t.Scope, t.Index, t.Amount, t.Version))
            .ToListAsync(cancellationToken);

        // Seçili ve önceki yıl, tek sorgu: tahsilat tarihinin yılı ve ayına göre kuruşlu toplam.
        var from = new DateOnly(year - 1, 1, 1);
        var to = new DateOnly(year + 1, 1, 1);
        var actuals = await dbContext
            .RevenueLines.AsNoTracking()
            .Where(l =>
                l.Status == RevenueLineStatus.Collected
                && l.CollectedDate >= from
                && l.CollectedDate < to
            )
            .GroupBy(l => new { l.CollectedDate!.Value.Year, l.CollectedDate!.Value.Month })
            .Select(g => new MonthlyActual(g.Key.Year, g.Key.Month, g.Sum(l => l.Amount)))
            .ToListAsync(cancellationToken);
        return new TargetYearData(targets, actuals);
    }

    public async Task<IReadOnlyList<TargetHistoryView>> ListHistoryAsync(
        Guid targetId,
        CancellationToken cancellationToken
    ) =>
        await (
            from change in dbContext.TargetChanges.AsNoTracking()
            join user in dbContext.Users.AsNoTracking() on change.ChangedBy equals user.Id
            where change.TargetId == targetId
            orderby change.Sequence
            select new TargetHistoryView(
                change.PreviousAmount,
                change.Amount,
                change.PastMonthCorrection,
                user.FullName,
                change.ChangedAt
            )
        ).ToListAsync(cancellationToken);

    public Task<Target?> GetForUpdateAsync(
        int year,
        TargetScope scope,
        int index,
        CancellationToken cancellationToken
    ) =>
        dbContext.Targets.SingleOrDefaultAsync(
            t => t.Year == year && t.Scope == scope && t.Index == index,
            cancellationToken
        );

    public void Add(Target target) => dbContext.Targets.Add(target);

    public void AddChange(TargetChange change) => dbContext.TargetChanges.Add(change);

    public async Task SaveAsync(
        Target target,
        uint? expectedVersion,
        CancellationToken cancellationToken
    )
    {
        if (expectedVersion is { } version)
        {
            dbContext.Entry(target).Property(t => t.Version).OriginalValue = version;
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new TargetConcurrencyConflictException();
        }
        catch (DbUpdateException exception) when (IsDuplicatePeriod(exception))
        {
            throw new TargetConcurrencyConflictException();
        }
    }

    /// <summary>Aynı dönemin hedefi bu arada başka bir istekle ilk kez konmuş (benzersiz indeks).</summary>
    private static bool IsDuplicatePeriod(DbUpdateException exception) =>
        exception.InnerException
            is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: TargetConfiguration.PeriodIndexName,
            };
}
