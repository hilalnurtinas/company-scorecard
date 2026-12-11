using System.Globalization;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Expenses;

namespace CompanyScorecard.Application.Features.Expenses;

public sealed record ExpenseResponse(
    Guid Id,
    DateOnly Date,
    string Period,
    Guid CategoryId,
    string CategoryName,
    string Amount,
    string AmountWhole,
    string? Description,
    Guid? RecurrenceId,
    bool PastPeriod,
    uint Version
);

public sealed record ExpenseSuggestionResponse(
    Guid RecurrenceId,
    string Period,
    DateOnly Date,
    Guid CategoryId,
    string CategoryName,
    string Amount,
    string AmountWhole,
    string? Description,
    bool PastPeriod
);

public sealed record ExpenseCategoryShareResponse(
    Guid CategoryId,
    string CategoryName,
    string Amount,
    string AmountWhole,
    int SharePercent
);

public sealed record ExpenseCategoryOptionResponse(Guid Id, string Name);

public sealed record ExpenseMonthResponse(
    string Period,
    string CurrentPeriod,
    string SelectableFrom,
    string SelectableTo,
    IReadOnlyList<ExpenseResponse> Expenses,
    IReadOnlyList<ExpenseSuggestionResponse> Suggestions,
    string Total,
    string TotalWhole,
    IReadOnlyList<ExpenseCategoryShareResponse> ByCategory,
    IReadOnlyList<ExpenseCategoryOptionResponse> Categories
);

public sealed record ExpenseRecurrenceResponse(
    Guid Id,
    string StartPeriod,
    string? EndPeriod,
    int DayOfMonth,
    Guid CategoryId,
    string CategoryName,
    string Amount,
    string AmountWhole,
    string? Description,
    uint Version
);

public sealed record ExpenseCategoryResponse(
    Guid Id,
    string Name,
    int ExpenseCount,
    int RecurrenceCount
);

/// <summary>
/// Yanıt biçimi (spec 0019): tutarlar değişmez kültürde tam (<c>85000.50</c>) ve kuruşsuz (<c>85001</c>,
/// <c>AwayFromZero</c>; BR-15); ay <c>YYYY-AA</c>. Toplamlar ve paylar burada, sunucuda hesaplanır (yasak 7).
/// </summary>
public static class ExpenseResponses
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static string Full(decimal value) => value.ToString("0.00", Invariant);

    public static string Whole(decimal value) =>
        ExpenseAmount.Whole(value).ToString("0", Invariant);

    public static ExpenseResponse From(ExpenseView view, DateOnly today) =>
        new(
            view.Id,
            view.Date,
            view.Period.ToString(),
            view.CategoryId,
            view.CategoryName,
            Full(view.Amount),
            Whole(view.Amount),
            view.Description,
            view.RecurrenceId,
            ExpensePeriods.IsPast(view.Period, today),
            view.Version
        );

    public static ExpenseRecurrenceResponse From(ExpenseRecurrence rule, string categoryName) =>
        new(
            rule.Id,
            rule.StartPeriod.ToString(),
            rule.EndPeriod?.ToString(),
            rule.DayOfMonth,
            rule.CategoryId,
            categoryName,
            Full(rule.Amount),
            Whole(rule.Amount),
            rule.Description,
            rule.Version
        );

    public static ExpenseCategoryResponse From(ExpenseCategoryUsage usage) =>
        new(usage.Id, usage.Name, usage.ExpenseCount, usage.RecurrenceCount);

    public static ExpenseMonthResponse Month(Period period, DateOnly today, ExpenseMonthData data)
    {
        var names = data.Categories.ToDictionary(c => c.Id, c => c.Name);
        var current = Period.FromDate(today);
        var summary = ExpenseSummary.Of(data.Expenses.Select(e => (e.CategoryId, e.Amount)));
        var suggestions = ExpenseSchedule.Suggestions(
            period,
            current,
            data.Recurrences,
            data.RecurrencesWithExpense,
            data.SkippedRecurrences
        );
        return new ExpenseMonthResponse(
            period.ToString(),
            current.ToString(),
            ExpensePeriods.From(today).ToString(),
            ExpensePeriods.To(today).ToString(),
            [.. data.Expenses.Select(e => From(e, today))],
            [
                .. suggestions.Select(s => new ExpenseSuggestionResponse(
                    s.Recurrence.Id,
                    s.Period.ToString(),
                    s.Date,
                    s.Recurrence.CategoryId,
                    names.GetValueOrDefault(s.Recurrence.CategoryId, string.Empty),
                    Full(s.Recurrence.Amount),
                    Whole(s.Recurrence.Amount),
                    s.Recurrence.Description,
                    ExpensePeriods.IsPast(s.Period, today)
                )),
            ],
            Full(summary.Total),
            Whole(summary.Total),
            [
                .. summary
                    .ByCategory.Select(c => new ExpenseCategoryShareResponse(
                        c.CategoryId,
                        names.GetValueOrDefault(c.CategoryId, string.Empty),
                        Full(c.Amount),
                        Whole(c.Amount),
                        c.SharePercent
                    ))
                    .OrderByDescending(c => decimal.Parse(c.Amount, Invariant))
                    .ThenBy(
                        c => c.CategoryName,
                        StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), false)
                    ),
            ],
            [.. data.Categories.Select(c => new ExpenseCategoryOptionResponse(c.Id, c.Name))]
        );
    }
}
