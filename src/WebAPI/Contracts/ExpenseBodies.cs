using CompanyScorecard.Application.Features.Expenses;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary><c>contracts/openapi.json</c> → <c>Expense</c> (spec 0019 Req 2, 4).</summary>
public sealed class ExpenseBody
{
    public required Guid Id { get; init; }

    public required DateOnly Date { get; init; }

    /// <summary>YYYY-AA.</summary>
    public required string Period { get; init; }

    public required Guid CategoryId { get; init; }

    public required string CategoryName { get; init; }

    /// <summary>Tam tutar, değişmez kültür.</summary>
    public required string Amount { get; init; }

    /// <summary>Kuruşsuz, AwayFromZero.</summary>
    public required string AmountWhole { get; init; }

    public string? Description { get; init; }

    public Guid? RecurrenceId { get; init; }

    public required bool PastPeriod { get; init; }

    public required uint Version { get; init; }

    public static ExpenseBody From(ExpenseResponse e) =>
        new()
        {
            Id = e.Id,
            Date = e.Date,
            Period = e.Period,
            CategoryId = e.CategoryId,
            CategoryName = e.CategoryName,
            Amount = e.Amount,
            AmountWhole = e.AmountWhole,
            Description = e.Description,
            RecurrenceId = e.RecurrenceId,
            PastPeriod = e.PastPeriod,
            Version = e.Version,
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>ExpenseSuggestion</c> (spec 0019 Req 7).</summary>
public sealed class ExpenseSuggestionBody
{
    public required Guid RecurrenceId { get; init; }

    public required string Period { get; init; }

    public required DateOnly Date { get; init; }

    public required Guid CategoryId { get; init; }

    public required string CategoryName { get; init; }

    public required string Amount { get; init; }

    public required string AmountWhole { get; init; }

    public string? Description { get; init; }

    public required bool PastPeriod { get; init; }

    public static ExpenseSuggestionBody From(ExpenseSuggestionResponse s) =>
        new()
        {
            RecurrenceId = s.RecurrenceId,
            Period = s.Period,
            Date = s.Date,
            CategoryId = s.CategoryId,
            CategoryName = s.CategoryName,
            Amount = s.Amount,
            AmountWhole = s.AmountWhole,
            Description = s.Description,
            PastPeriod = s.PastPeriod,
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>ExpenseCategoryShare</c> (spec 0019 Req 3).</summary>
public sealed class ExpenseCategoryShareBody
{
    public required Guid CategoryId { get; init; }

    public required string CategoryName { get; init; }

    public required string Amount { get; init; }

    public required string AmountWhole { get; init; }

    public required int SharePercent { get; init; }
}

/// <summary><c>contracts/openapi.json</c> → <c>ExpenseCategoryOption</c>.</summary>
public sealed class ExpenseCategoryOptionBody
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }
}

/// <summary><c>contracts/openapi.json</c> → <c>ExpenseMonth</c> (spec 0019 Req 1–3, 7).</summary>
public sealed class ExpenseMonthBody
{
    public required string Period { get; init; }

    public required string CurrentPeriod { get; init; }

    public required string SelectableFrom { get; init; }

    public required string SelectableTo { get; init; }

    public required IReadOnlyList<ExpenseBody> Expenses { get; init; }

    public required IReadOnlyList<ExpenseSuggestionBody> Suggestions { get; init; }

    public required string Total { get; init; }

    public required string TotalWhole { get; init; }

    public required IReadOnlyList<ExpenseCategoryShareBody> ByCategory { get; init; }

    public required IReadOnlyList<ExpenseCategoryOptionBody> Categories { get; init; }

    public static ExpenseMonthBody From(ExpenseMonthResponse m) =>
        new()
        {
            Period = m.Period,
            CurrentPeriod = m.CurrentPeriod,
            SelectableFrom = m.SelectableFrom,
            SelectableTo = m.SelectableTo,
            Expenses = [.. m.Expenses.Select(ExpenseBody.From)],
            Suggestions = [.. m.Suggestions.Select(ExpenseSuggestionBody.From)],
            Total = m.Total,
            TotalWhole = m.TotalWhole,
            ByCategory =
            [
                .. m.ByCategory.Select(c => new ExpenseCategoryShareBody
                {
                    CategoryId = c.CategoryId,
                    CategoryName = c.CategoryName,
                    Amount = c.Amount,
                    AmountWhole = c.AmountWhole,
                    SharePercent = c.SharePercent,
                }),
            ],
            Categories =
            [
                .. m.Categories.Select(c => new ExpenseCategoryOptionBody
                {
                    Id = c.Id,
                    Name = c.Name,
                }),
            ],
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>ExpenseRecurrence</c> (spec 0019 Req 8).</summary>
public sealed class ExpenseRecurrenceBody
{
    public required Guid Id { get; init; }

    public required string StartPeriod { get; init; }

    public string? EndPeriod { get; init; }

    public required int DayOfMonth { get; init; }

    public required Guid CategoryId { get; init; }

    public required string CategoryName { get; init; }

    public required string Amount { get; init; }

    public required string AmountWhole { get; init; }

    public string? Description { get; init; }

    public required uint Version { get; init; }

    public static ExpenseRecurrenceBody From(ExpenseRecurrenceResponse r) =>
        new()
        {
            Id = r.Id,
            StartPeriod = r.StartPeriod,
            EndPeriod = r.EndPeriod,
            DayOfMonth = r.DayOfMonth,
            CategoryId = r.CategoryId,
            CategoryName = r.CategoryName,
            Amount = r.Amount,
            AmountWhole = r.AmountWhole,
            Description = r.Description,
            Version = r.Version,
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>ExpenseCategory</c> (spec 0019 Req 5).</summary>
public sealed class ExpenseCategoryBody
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public required int ExpenseCount { get; init; }

    public required int RecurrenceCount { get; init; }

    public static ExpenseCategoryBody From(ExpenseCategoryResponse c) =>
        new()
        {
            Id = c.Id,
            Name = c.Name,
            ExpenseCount = c.ExpenseCount,
            RecurrenceCount = c.RecurrenceCount,
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>ExpenseCategoryList</c>.</summary>
public sealed class ExpenseCategoryListBody
{
    public required IReadOnlyList<ExpenseCategoryBody> Categories { get; init; }
}
