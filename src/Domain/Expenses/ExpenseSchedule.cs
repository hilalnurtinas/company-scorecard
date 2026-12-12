using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Expenses;

/// <summary>Bir ayın önerisi: kural, ay ve önerilen tarih (değerler kuralın güncel değerleridir).</summary>
public sealed record ExpenseSuggestion(ExpenseRecurrence Recurrence, Period Period, DateOnly Date);

/// <summary>
/// Önerilen tekrarlı giderler (spec 0019 Req 7, BR-13) — saf hesap, saklanmaz. Seçili ay bu ay ya da daha önce
/// ise, o ayda etkin olan, o ay için kuraldan gideri olmayan ve atlanmamış her kural bir öneri üretir. Gelecek ay
/// için öneri yoktur.
/// </summary>
public static class ExpenseSchedule
{
    public static IReadOnlyList<ExpenseSuggestion> Suggestions(
        Period period,
        Period currentPeriod,
        IEnumerable<ExpenseRecurrence> recurrences,
        IReadOnlySet<Guid> recurrencesWithExpense,
        IReadOnlySet<Guid> skippedRecurrences
    )
    {
        ArgumentNullException.ThrowIfNull(recurrences);
        ArgumentNullException.ThrowIfNull(recurrencesWithExpense);
        ArgumentNullException.ThrowIfNull(skippedRecurrences);
        if (period > currentPeriod)
        {
            return [];
        }

        return
        [
            .. recurrences
                .Where(r =>
                    r.IsActiveIn(period)
                    && !recurrencesWithExpense.Contains(r.Id)
                    && !skippedRecurrences.Contains(r.Id)
                )
                .Select(r => new ExpenseSuggestion(r, period, r.DateIn(period)))
                .OrderBy(s => s.Date)
                .ThenBy(s => s.Recurrence.CreatedAt),
        ];
    }

    /// <summary>Bu kuralın bu ay için önerisi var mı (onay ve atlama isteklerinin ön koşulu).</summary>
    public static bool IsSuggested(
        ExpenseRecurrence recurrence,
        Period period,
        Period currentPeriod,
        bool hasExpense,
        bool isSkipped
    ) => period <= currentPeriod && recurrence.IsActiveIn(period) && !hasExpense && !isSkipped;
}
