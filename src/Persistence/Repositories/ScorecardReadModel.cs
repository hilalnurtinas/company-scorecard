using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>
/// Karnenin okumaları (Scorecard; spec 0016). Tanım birliği (plan R1): açık hat
/// <see cref="IQuoteRepository.ListOpenAsync"/>'e, kartlar <see cref="IRevenueLineRepository.GetSummaryAsync"/>'e,
/// ay hedefi ve gerçekleşme <see cref="ITargetRepository.GetYearAsync"/>'e (pencerenin her yılı için) devredilir.
/// Gider ayı <see cref="IExpenseRepository.GetMonthAsync"/>'e devredilir (spec 0020). Yeni sorgular yalnız planlı
/// gelir ve geçmiş ay işaretidir. Her sorgu izlenmeden (<c>AsNoTracking</c>) ve
/// kiracı filtresinden geçer; filtre atlanmaz, ham SQL yok. Hiçbir şey yazılmaz (mimari yasak 4).
/// </summary>
internal sealed class ScorecardReadModel(
    ScorecardDbContext dbContext,
    IQuoteRepository quotes,
    IRevenueLineRepository lines,
    ITargetRepository targets,
    IExpenseRepository expenses
) : IScorecardReadModel
{
    public Task<ExpenseMonthData> GetExpenseMonthAsync(
        Period period,
        CancellationToken cancellationToken
    ) => expenses.GetMonthAsync(period, cancellationToken);

    private static readonly EventLogType[] ExpenseEvents =
    [
        EventLogType.ExpenseAdded,
        EventLogType.ExpenseChanged,
        EventLogType.ExpenseDeleted,
    ];

    private static readonly EventLogType[] CollectionEvents =
    [
        EventLogType.Collected,
        EventLogType.CollectionReversed,
    ];

    public Task<IReadOnlyList<OpenQuote>> GetOpenQuotesAsync(CancellationToken cancellationToken) =>
        quotes.ListOpenAsync(null, cancellationToken);

    public Task<CollectionSummaryView> GetCollectionSummaryAsync(
        Period currentMonth,
        CancellationToken cancellationToken
    ) => lines.GetSummaryAsync(currentMonth, cancellationToken);

    public async Task<ScorecardMonthsData> GetMonthsAsync(
        Period from,
        Period to,
        CancellationToken cancellationToken
    )
    {
        var monthTargets = new Dictionary<Period, decimal>();
        var actuals = new Dictionary<Period, decimal>();

        // Yıl okuması seçili yılın hedeflerini, seçili ve önceki yılın gerçekleşmesini döner; pencere en çok
        // iki takvim yılına yayılır, her yıl bir kez okunur.
        for (var year = from.Year; year <= to.Year; year++)
        {
            var data = await targets.GetYearAsync(year, cancellationToken);
            foreach (var target in data.Targets)
            {
                if (target is { Scope: TargetScope.Month, Amount: { } amount })
                {
                    var period = new Period(year, target.Index);
                    if (period >= from && period <= to)
                    {
                        monthTargets[period] = amount;
                    }
                }
            }

            foreach (var actual in data.Actuals)
            {
                var period = new Period(actual.Year, actual.Month);
                if (period >= from && period <= to)
                {
                    actuals[period] = actual.Total;
                }
            }
        }

        return new ScorecardMonthsData(monthTargets, actuals);
    }

    public async Task<IReadOnlyDictionary<Period, decimal>> GetPendingTotalsAsync(
        Period from,
        Period to,
        CancellationToken cancellationToken
    )
    {
        // Tek sorgu: dönem başına kuruşlu toplam, veritabanında. Spec 0031 (BR-17, plan R5): iptal edilmiş işin
        // tahsil edilmemiş satırları planlı gelire girmez.
        var totals = await (
            from l in dbContext.RevenueLines.AsNoTracking()
            join j in dbContext.Jobs.AsNoTracking() on l.JobId equals j.Id
            where
                l.Status == RevenueLineStatus.Pending
                && j.Status != JobStatus.Cancelled
                && l.Period >= @from
                && l.Period <= to
            select l
        )
            .GroupBy(l => l.Period)
            .Select(g => new { Period = g.Key, Total = g.Sum(l => l.Amount) })
            .ToListAsync(cancellationToken);
        return totals.ToDictionary(t => t.Period, t => t.Total);
    }

    public async Task<IReadOnlySet<Period>> GetPastMonthChangedPeriodsAsync(
        Period from,
        Period to,
        CancellationToken cancellationToken
    )
    {
        var firstDay = from.FirstDay;
        var lastDay = to.LastDay;

        // Tahsilat ve geri almada ay tahsilat tarihinindir; ay hedefinde hedefin dönemi. Bölme olayı ayrıca
        // sayılmaz (aynı işlemin tahsilat olayı sayılır); elle çeyrek hedefi ay işareti koymaz.
        var rows = await dbContext
            .EventLog.AsNoTracking()
            .Where(e =>
                e.PastMonthCorrection == true
                && (
                    (CollectionEvents.Contains(e.Type) && e.Date >= firstDay && e.Date <= lastDay)
                    || (
                        e.Type == EventLogType.TargetChanged
                        && e.TargetScope == TargetScope.Month
                        && e.Period!.Value >= from
                        && e.Period!.Value <= to
                    )
                )
            )
            .Select(e => new
            {
                e.Type,
                e.Date,
                e.Period,
            })
            .Distinct()
            .ToListAsync(cancellationToken);
        var periods = rows.Select(r =>
                r.Type == EventLogType.TargetChanged
                    ? r.Period!.Value
                    : Period.FromDate(r.Date!.Value)
            )
            .ToHashSet();

        // Gider olayları (spec 0020 CB-4): ay giderin ayıdır; değiştirmede eski ve yeni ay ayrı ayrı. Bayrak eski
        // ya da yeni ay geçmişse konduğundan her ay, olayın oluştuğu ayda (kurum saati) geçmişse sayılır: Kasım'da
        // Ekim → Kasım değiştirmesi yalnız Ekim'i işaretler, Aralık'ta bakıldığında da.
        var expenseRows = await dbContext
            .EventLog.AsNoTracking()
            .Where(e =>
                e.PastMonthCorrection == true
                && ExpenseEvents.Contains(e.Type)
                && (
                    (e.Date >= firstDay && e.Date <= lastDay)
                    || (e.PreviousDate >= firstDay && e.PreviousDate <= lastDay)
                )
            )
            .Select(e => new
            {
                e.Date,
                e.PreviousDate,
                e.OccurredAt,
            })
            .Distinct()
            .ToListAsync(cancellationToken);
        foreach (var row in expenseRows)
        {
            var eventMonth = Period.FromDate(OrganizationClock.Today(row.OccurredAt));
            foreach (var date in new[] { row.Date, row.PreviousDate })
            {
                if (
                    date is { } d
                    && d >= firstDay
                    && d <= lastDay
                    && Period.FromDate(d) < eventMonth
                    && Period.FromDate(d) < to
                )
                {
                    periods.Add(Period.FromDate(d));
                }
            }
        }
        return periods;
    }

    public Task<bool> HasAnyExpenseAsync(CancellationToken cancellationToken) =>
        dbContext.Expenses.AsNoTracking().AnyAsync(cancellationToken);

    public async Task<WeekMovementView> GetWeekMovementAsync(
        DateOnly from,
        DateOnly to,
        DateTimeOffset openedFrom,
        DateTimeOffset openedTo,
        CancellationToken cancellationToken
    )
    {
        // Spec 0038 Req 6: tahsilat tarihi o haftada olan tahsilatlar (iptal edilmiş işin tahsil edilmiş satırı da
        // gerçekleşmededir, spec 0031); kapanış tarihi o haftada olan KAZANILDI teklifler, geçerli sürüm tutarıyla;
        // o hafta açılan teklifsiz işler (spec 0036).
        var collected = await dbContext
            .RevenueLines.AsNoTracking()
            .Where(l =>
                l.Status == RevenueLineStatus.Collected
                && l.CollectedDate >= from
                && l.CollectedDate <= to
            )
            .GroupBy(l => 1)
            .Select(g => new { Total = g.Sum(l => l.Amount), Count = g.Count() })
            .SingleOrDefaultAsync(cancellationToken);
        var won = await (
            from q in dbContext.Quotes.AsNoTracking()
            join r in dbContext.QuoteRevisions.AsNoTracking() on q.Id equals r.QuoteId
            where
                r.RevisionNo == q.CurrentRevisionNo
                && q.Status == QuoteStatus.Won
                && q.ClosedDate >= @from
                && q.ClosedDate <= to
            select r.Amount
        )
            .GroupBy(a => 1)
            .Select(g => new { Total = g.Sum(), Count = g.Count() })
            .SingleOrDefaultAsync(cancellationToken);
        var directJobs = await dbContext
            .Jobs.AsNoTracking()
            .CountAsync(
                j => j.QuoteId == null && j.CreatedAt >= openedFrom && j.CreatedAt < openedTo,
                cancellationToken
            );
        return new WeekMovementView(
            collected?.Total ?? 0m,
            collected?.Count ?? 0,
            won?.Count ?? 0,
            won?.Total ?? 0m,
            directJobs
        );
    }

    public async Task<IReadOnlyList<OverdueLineView>> GetOldestOverdueAsync(
        Period currentMonth,
        int take,
        CancellationToken cancellationToken
    ) =>
        await (
            from l in dbContext.RevenueLines.AsNoTracking()
            join j in dbContext.Jobs.AsNoTracking() on l.JobId equals j.Id
            join c in dbContext.Customers.AsNoTracking() on j.CustomerId equals c.Id
            where
                l.Status == RevenueLineStatus.Pending
                && j.Status != JobStatus.Cancelled
                && l.Period < currentMonth
            orderby l.Period, j.Sequence, l.Sequence
            select new OverdueLineView(j.Number, c.Title, l.Period, l.Amount)
        )
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<bool> HasAnyDataAsync(CancellationToken cancellationToken) =>
        await dbContext.Quotes.AsNoTracking().AnyAsync(cancellationToken)
        || await dbContext.Jobs.AsNoTracking().AnyAsync(cancellationToken)
        || await dbContext
            .Targets.AsNoTracking()
            .AnyAsync(t => t.Amount != null, cancellationToken);
}
