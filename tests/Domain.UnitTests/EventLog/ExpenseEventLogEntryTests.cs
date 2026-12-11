using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Expenses;

namespace CompanyScorecard.Domain.UnitTests.EventLog;

/// <summary>
/// Spec 0019 — AC-9 (olay kaydı: geçmiş ay işareti eski ya da yeni tarihe bakar; açıklama yazılmaz; plan R4, R9).
/// </summary>
public sealed class ExpenseEventLogEntryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 12);
    private static readonly Guid Org = Guid.CreateVersion7();
    private static readonly Guid User = Guid.CreateVersion7();
    private static readonly Guid Category = Guid.CreateVersion7();

    [Fact]
    public void ExpenseAdded_PastFlagByPeriod_NoDescription()
    {
        var december = Expense.Create(
            Org,
            new DateOnly(2026, 12, 1),
            Category,
            46_000m,
            "Ayşe Demir maaşı",
            null,
            Now
        );
        var added = EventLogEntry.ExpenseAdded(december, User, Today, Now);
        added.Type.ShouldBe(EventLogType.ExpenseAdded);
        added.EntityType.ShouldBe(EventLogEntry.ExpenseEntityType);
        added.EntityId.ShouldBe(december.Id);
        (added.Date, added.Amount, added.Period, added.CategoryId).ShouldBe(
            (new DateOnly(2026, 12, 1), 46_000m, new Period(2026, 12), Category)
        );
        added.PastMonthCorrection.ShouldBe(false);
        added.PreviousDate.ShouldBeNull();
        added.PreviousAmount.ShouldBeNull();

        // Hiçbir dize alanı açıklamayı taşımaz (KVKK).
        typeof(EventLogEntry)
            .GetProperties()
            .Where(p => p.PropertyType == typeof(string))
            .Select(p => (string?)p.GetValue(added))
            .ShouldAllBe(v => v == null || !v.Contains("Ayşe"));

        var november = Expense.Create(
            Org,
            new DateOnly(2026, 11, 27),
            Category,
            7_800m,
            null,
            null,
            Now
        );
        EventLogEntry.ExpenseAdded(november, User, Today, Now).PastMonthCorrection.ShouldBe(true);
        EventLogEntry.ExpenseDeleted(november, User, Today, Now).PastMonthCorrection.ShouldBe(true);
    }

    [Fact]
    public void ExpenseChanged_PastFlagWhenOldOrNewDateIsPast()
    {
        var expense = Expense.Create(
            Org,
            new DateOnly(2026, 12, 5),
            Category,
            92_000m,
            null,
            null,
            Now
        );
        var toNovember = expense.Change(new DateOnly(2026, 11, 27), Category, 92_000m, null)!;
        var changed = EventLogEntry.ExpenseChanged(expense, toNovember, User, Today, Now);
        changed.PastMonthCorrection.ShouldBe(true);
        (changed.PreviousDate, changed.Date).ShouldBe(
            (new DateOnly(2026, 12, 5), new DateOnly(2026, 11, 27))
        );

        var backToDecember = expense.Change(new DateOnly(2026, 12, 6), Category, 95_000m, null)!;
        var changedBack = EventLogEntry.ExpenseChanged(expense, backToDecember, User, Today, Now);
        changedBack.PastMonthCorrection.ShouldBe(true);
        (changedBack.PreviousAmount, changedBack.Amount).ShouldBe((92_000m, 95_000m));

        var inDecember = expense.Change(new DateOnly(2026, 12, 7), Category, 95_000m, null)!;
        EventLogEntry
            .ExpenseChanged(expense, inDecember, User, Today, Now)
            .PastMonthCorrection.ShouldBe(false);
    }

    [Fact]
    public void RecurrenceEvents_PeriodAndAmounts()
    {
        var rule = ExpenseRecurrence.Create(
            Org,
            new DateOnly(2026, 1, 1),
            Category,
            46_000m,
            "Kira",
            null,
            Now
        );
        var added = EventLogEntry.ExpenseRecurrenceChanged(
            rule,
            EventLogType.ExpenseRecurrenceAdded,
            null,
            User,
            Now
        );
        (added.EntityType, added.Period, added.Amount, added.PreviousAmount).ShouldBe(
            (EventLogEntry.ExpenseRecurrenceEntityType, new Period(2026, 1), 46_000m, null)
        );
        added.PastMonthCorrection.ShouldBeNull();

        rule.Update(Category, 48_000m, "Kira", null);
        EventLogEntry
            .ExpenseRecurrenceChanged(
                rule,
                EventLogType.ExpenseRecurrenceChanged,
                46_000m,
                User,
                Now
            )
            .PreviousAmount.ShouldBe(46_000m);

        rule.End(new Period(2026, 12));
        EventLogEntry
            .ExpenseRecurrenceChanged(rule, EventLogType.ExpenseRecurrenceEnded, null, User, Now)
            .Period.ShouldBe(new Period(2026, 12));

        Should.Throw<ArgumentOutOfRangeException>(() =>
            EventLogEntry.ExpenseRecurrenceChanged(rule, EventLogType.ExpenseAdded, null, User, Now)
        );
    }
}
