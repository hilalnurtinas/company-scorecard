using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Expenses;

namespace CompanyScorecard.Domain.UnitTests.Expenses;

/// <summary>Spec 0019 — AC-1, AC-3 (gider oluşturma ve değiştirme; ay tarihten gelir), AC-2 (açıklama sınırı).</summary>
public sealed class ExpenseTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Org = Guid.CreateVersion7();
    private static readonly Guid Personnel = Guid.CreateVersion7();
    private static readonly Guid Office = Guid.CreateVersion7();

    [Fact]
    public void Create_PeriodFromDate_DescriptionTrimmed()
    {
        var expense = Expense.Create(
            Org,
            new DateOnly(2026, 12, 3),
            Personnel,
            85_000.50m,
            "  Aralık maaşları ",
            null,
            Now
        );
        expense.Period.ShouldBe(new Period(2026, 12));
        expense.Description.ShouldBe("Aralık maaşları");
        expense.RecurrenceId.ShouldBeNull();
        Expense
            .Create(Org, new DateOnly(2026, 12, 3), Personnel, 1m, "   ", null, Now)
            .Description.ShouldBeNull();
    }

    [Fact]
    public void Create_InvalidValues_Rejected()
    {
        var date = new DateOnly(2026, 12, 3);
        Should.Throw<ArgumentOutOfRangeException>(() =>
            Expense.Create(Org, date, Personnel, 0m, null, null, Now)
        );
        Should.Throw<ArgumentOutOfRangeException>(() =>
            Expense.Create(Org, date, Personnel, 1.005m, null, null, Now)
        );
        Should.Throw<ArgumentException>(() =>
            Expense.Create(Org, date, Guid.Empty, 1m, null, null, Now)
        );
        Should.Throw<ArgumentException>(() =>
            Expense.Create(Org, date, Personnel, 1m, new string('a', 201), null, Now)
        );
        Expense
            .Create(Org, date, Personnel, 1m, new string('a', 200), null, Now)
            .Description!.Length.ShouldBe(200);
    }

    [Fact]
    public void Change_ReturnsPreviousValues_NoChangeIsNull()
    {
        var expense = Expense.Create(
            Org,
            new DateOnly(2026, 12, 5),
            Personnel,
            92_000m,
            "Saha",
            null,
            Now
        );
        expense.Change(new DateOnly(2026, 12, 5), Personnel, 92_000m, " Saha ").ShouldBeNull();

        var change = expense
            .Change(new DateOnly(2026, 11, 27), Office, 95_000m, null)
            .ShouldNotBeNull();
        change.ShouldBe(new ExpenseChange(new DateOnly(2026, 12, 5), 92_000m, Personnel));
        expense.Period.ShouldBe(new Period(2026, 11));
        expense.CategoryId.ShouldBe(Office);
        expense.Description.ShouldBeNull();
        expense.IsPastPeriod(new DateOnly(2026, 12, 12)).ShouldBeTrue();
        expense.IsPastPeriod(new DateOnly(2026, 11, 30)).ShouldBeFalse();
    }
}
