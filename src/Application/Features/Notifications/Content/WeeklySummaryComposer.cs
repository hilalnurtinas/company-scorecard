using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Expenses;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Notifications;
using CompanyScorecard.Domain.Scorecard;

namespace CompanyScorecard.Application.Features.Notifications.Content;

/// <summary>
/// Özetin içeriği (spec 0038 Req 5–8; plan R4): dört kahraman sayı karnenin kendi okumalarından ve aynı hesapla gelir
/// (<see cref="IScorecardReadModel"/>, <see cref="ScorecardMath"/>, <see cref="ExpenseSummary"/> — karne sorgusuyla
/// aynı tanımlar; ayrı hesap ya da özet tablosu yok, değişmez 4). Geçen hafta ve en eski geciken satırlar aynı okuma
/// modelinin salt okuma metotlarındandır. Çağıranın kiracı kapsamında okur; hiçbir şey yazmaz.
/// </summary>
public sealed class WeeklySummaryComposer(IScorecardReadModel readModel)
{
    /// <summary>E-postada gösterilen en eski geciken satır sayısı (Req 7).</summary>
    public const int OverdueLines = 5;

    public async Task<WeeklySummaryContent> ComposeAsync(
        string organizationName,
        string timeZoneId,
        SummaryWeek week,
        DateTimeOffset preparedAt,
        CancellationToken cancellationToken
    )
    {
        var thisMonth = week.ThisMonth;
        var today = week.Monday;
        var firstMonth = week.IsFirstWeekOfMonth ? week.PreviousMonth : thisMonth;

        // Okumalar aynı bağlamda sırayla (bağlam eşzamanlı kullanılamaz).
        var open = await readModel.GetOpenQuotesAsync(cancellationToken);
        var summary = await readModel.GetCollectionSummaryAsync(thisMonth, cancellationToken);
        var months = await readModel.GetMonthsAsync(firstMonth, thisMonth, cancellationToken);
        var expenses = await readModel.GetExpenseMonthAsync(thisMonth, cancellationToken);
        var movement = await readModel.GetWeekMovementAsync(
            week.PreviousWeekStart,
            week.PreviousWeekEnd,
            SummaryWeek.StartOfDay(week.PreviousWeekStart, timeZoneId),
            SummaryWeek.StartOfDay(week.Monday, timeZoneId),
            cancellationToken
        );
        var oldest = await readModel.GetOldestOverdueAsync(
            thisMonth,
            OverdueLines,
            cancellationToken
        );

        // Karne: bu ayın gerçekleşmesi İş ve Gelir Planı özetinin bu ay tahsil edilen tutarıdır; gider bu ay girilmiş
        // giderlerin toplamıdır (spec 0016, 0020).
        var actual = summary.CollectedTotal;
        var monthTarget = months.Targets.TryGetValue(thisMonth, out var t) ? t : (decimal?)null;
        var expenseTotal = ExpenseSummary
            .Of(expenses.Expenses.Select(e => (e.CategoryId, e.Amount)))
            .Total;

        WeeklySummaryClosing? closing = null;
        if (week.IsFirstWeekOfMonth)
        {
            var previous = week.PreviousMonth;
            var previousTarget = months.Targets.TryGetValue(previous, out var pt)
                ? pt
                : (decimal?)null;
            var previousActual = months.Actuals.GetValueOrDefault(previous);
            closing = new WeeklySummaryClosing(
                previous,
                previousActual,
                previousTarget,
                ScorecardMath.Progress(previousActual, previousTarget).Percent
            );
        }

        return new WeeklySummaryContent(
            organizationName,
            week,
            preparedAt,
            new WeeklySummaryTarget(
                thisMonth,
                actual,
                monthTarget,
                ScorecardMath.Progress(actual, monthTarget).Percent
            ),
            open.Sum(q => q.Amount),
            open.Count,
            actual,
            expenseTotal,
            new WeeklySummaryOverdue(
                summary.OverdueTotal,
                summary.OverdueCount,
                [
                    .. oldest.Select(l => new WeeklySummaryOverdueLine(
                        l.JobNumber,
                        l.CustomerTitle,
                        l.Period,
                        l.Amount,
                        RevenueLineState.Of(RevenueLineStatus.Pending, l.Period, today).OverdueDays
                            ?? 0
                    )),
                ]
            ),
            new WeeklySummaryMovement(
                movement.CollectedTotal,
                movement.CollectedCount,
                movement.WonCount,
                movement.WonTotal,
                movement.DirectJobCount
            ),
            closing
        );
    }
}
