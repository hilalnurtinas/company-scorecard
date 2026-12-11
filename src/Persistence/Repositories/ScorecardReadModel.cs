using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>
/// Karnenin okumaları (Scorecard; spec 0016). Tanım birliği (plan R1): açık hat
/// <see cref="IQuoteRepository.ListOpenAsync"/>'e, kartlar <see cref="IRevenueLineRepository.GetSummaryAsync"/>'e,
/// ay hedefi ve gerçekleşme <see cref="ITargetRepository.GetYearAsync"/>'e (pencerenin her yılı için) devredilir.
/// Yeni sorgular yalnız planlı gelir ve geçmiş ay işaretidir. Her sorgu izlenmeden (<c>AsNoTracking</c>) ve
/// kiracı filtresinden geçer; filtre atlanmaz, ham SQL yok. Hiçbir şey yazılmaz (mimari yasak 4).
/// </summary>
internal sealed class ScorecardReadModel(
    ScorecardDbContext dbContext,
    IQuoteRepository quotes,
    IRevenueLineRepository lines,
    ITargetRepository targets
) : IScorecardReadModel
{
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
        // Tek sorgu: dönem başına kuruşlu toplam, veritabanında.
        var totals = await dbContext
            .RevenueLines.AsNoTracking()
            .Where(l => l.Status == RevenueLineStatus.Pending && l.Period >= from && l.Period <= to)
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
        return rows.Select(r =>
                r.Type == EventLogType.TargetChanged
                    ? r.Period!.Value
                    : Period.FromDate(r.Date!.Value)
            )
            .ToHashSet();
    }

    public async Task<bool> HasAnyDataAsync(CancellationToken cancellationToken) =>
        await dbContext.Quotes.AsNoTracking().AnyAsync(cancellationToken)
        || await dbContext.Jobs.AsNoTracking().AnyAsync(cancellationToken)
        || await dbContext
            .Targets.AsNoTracking()
            .AnyAsync(t => t.Amount != null, cancellationToken);
}
