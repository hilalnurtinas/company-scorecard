using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Expenses;

namespace CompanyScorecard.Domain.UnitTests.Expenses;

/// <summary>
/// Spec 0019 — AC-6 (öneri: sonraki aylar, gün taşması, bitiş, gelecek ay yok), AC-7 (onaylanan ve atlanan ay
/// önerilmez), AC-8 (kural değişikliği öneriye yansır; plan R2, R6). Spec 0020 CB-3 (`Planned`).
/// </summary>
public sealed class ExpenseScheduleTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 31, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Org = Guid.CreateVersion7();
    private static readonly Guid Rent = Guid.CreateVersion7();
    private static readonly HashSet<Guid> None = [];

    private static ExpenseRecurrence Rule(DateOnly first, Period? end = null) =>
        ExpenseRecurrence.Create(Org, first, Rent, 46_000m, "Ofis kirası", end, Now);

    [Fact]
    public void DateIn_ShortMonthUsesLastDay()
    {
        var rule = Rule(new DateOnly(2026, 1, 31));
        rule.DateIn(new Period(2026, 2)).ShouldBe(new DateOnly(2026, 2, 28));
        rule.DateIn(new Period(2028, 2)).ShouldBe(new DateOnly(2028, 2, 29));
        rule.DateIn(new Period(2026, 3)).ShouldBe(new DateOnly(2026, 3, 31));
        rule.DateIn(new Period(2026, 4)).ShouldBe(new DateOnly(2026, 4, 30));
    }

    [Fact]
    public void Suggestions_NextMonthsUntilEnd_NotFuture()
    {
        var rule = Rule(new DateOnly(2026, 1, 31), new Period(2026, 3));
        var current = new Period(2026, 12);

        Suggest(rule, new Period(2026, 2), current)
            .Single()
            .Date.ShouldBe(new DateOnly(2026, 2, 28));
        Suggest(rule, new Period(2026, 3), current)
            .Single()
            .Date.ShouldBe(new DateOnly(2026, 3, 31));
        Suggest(rule, new Period(2026, 4), current).ShouldBeEmpty();
        Suggest(rule, new Period(2025, 12), current).ShouldBeEmpty();

        // Gelecek ayda öneri yok; bu ay var.
        var open = Rule(new DateOnly(2026, 1, 31));
        Suggest(open, new Period(2026, 12), current).ShouldHaveSingleItem();
        Suggest(open, new Period(2027, 1), current).ShouldBeEmpty();
    }

    [Fact]
    public void Suggestions_ConfirmedOrSkippedMonthNotSuggested()
    {
        var rule = Rule(new DateOnly(2026, 1, 31));
        var period = new Period(2026, 5);
        var current = new Period(2026, 12);
        ExpenseSchedule
            .Suggestions(period, current, [rule], new HashSet<Guid> { rule.Id }, None)
            .ShouldBeEmpty();
        ExpenseSchedule
            .Suggestions(period, current, [rule], None, new HashSet<Guid> { rule.Id })
            .ShouldBeEmpty();
        ExpenseSchedule.IsSuggested(rule, period, current, false, false).ShouldBeTrue();
        ExpenseSchedule.IsSuggested(rule, period, current, true, false).ShouldBeFalse();
        ExpenseSchedule.IsSuggested(rule, period, current, false, true).ShouldBeFalse();
        ExpenseSchedule
            .IsSuggested(rule, new Period(2027, 1), current, false, false)
            .ShouldBeFalse();
    }

    [Fact]
    public void Suggestions_UseRuleCurrentValues_SortedByDate()
    {
        var late = Rule(new DateOnly(2026, 1, 20));
        var early = Rule(new DateOnly(2026, 1, 15));
        late.Update(Rent, 48_000m, "Ofis kirası (zamlı)", null).ShouldBeTrue();

        var suggestions = Suggestions([late, early], new Period(2026, 12), new Period(2026, 12));
        suggestions.Select(s => s.Date.Day).ShouldBe([15, 20]);
        suggestions[1].Recurrence.Amount.ShouldBe(48_000m);
    }

    [Fact]
    public void Recurrence_EndBeforeStart_Rejected()
    {
        Should.Throw<ArgumentOutOfRangeException>(() =>
            Rule(new DateOnly(2026, 5, 1), new Period(2026, 4))
        );
        var rule = Rule(new DateOnly(2026, 5, 1));
        Should.Throw<ArgumentOutOfRangeException>(() => rule.End(new Period(2026, 4)));
        rule.End(new Period(2026, 5)).ShouldBeTrue();
        rule.End(new Period(2026, 5)).ShouldBeFalse();
        rule.IsActiveIn(new Period(2026, 6)).ShouldBeFalse();
    }

    // Spec 0020 CB-3: projeksiyonun planlı gideri — öneriyle aynı süzgeç, ileri ayda da.
    [Fact]
    public void Planned_FutureMonthCounted_EndedConfirmedOrSkippedNot()
    {
        var open = Rule(new DateOnly(2026, 1, 31));
        var ended = Rule(new DateOnly(2026, 1, 15), new Period(2026, 12));
        var confirmed = Rule(new DateOnly(2026, 1, 10));
        var skipped = Rule(new DateOnly(2026, 1, 5));
        var future = new Period(2027, 2);

        var planned = ExpenseSchedule.Planned(
            future,
            [open, ended, confirmed, skipped],
            new HashSet<Guid> { confirmed.Id },
            new HashSet<Guid> { skipped.Id }
        );

        planned.ShouldHaveSingleItem().Id.ShouldBe(open.Id);
        ExpenseSchedule.Planned(new Period(2025, 12), [open], None, None).ShouldBeEmpty();
    }

    private static IReadOnlyList<ExpenseSuggestion> Suggest(
        ExpenseRecurrence rule,
        Period period,
        Period current
    ) => ExpenseSchedule.Suggestions(period, current, [rule], None, None);

    private static IReadOnlyList<ExpenseSuggestion> Suggestions(
        IEnumerable<ExpenseRecurrence> rules,
        Period period,
        Period current
    ) => ExpenseSchedule.Suggestions(period, current, rules, None, None);
}
