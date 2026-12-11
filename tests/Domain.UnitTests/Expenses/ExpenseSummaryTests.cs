using CompanyScorecard.Domain.Expenses;

namespace CompanyScorecard.Domain.UnitTests.Expenses;

/// <summary>Spec 0019 — AC-4 (toplam, kategori payı aşağı yuvarlanır, büyükten küçüğe; plan R1).</summary>
public sealed class ExpenseSummaryTests
{
    private static readonly Guid Personnel = Guid.CreateVersion7();
    private static readonly Guid Contractor = Guid.CreateVersion7();
    private static readonly Guid Office = Guid.CreateVersion7();
    private static readonly Guid Marketing = Guid.CreateVersion7();

    [Fact]
    public void Of_MockupMonth()
    {
        var summary = ExpenseSummary.Of([
            (Office, 46_000m),
            (Personnel, 310_000m),
            (Contractor, 92_000m),
            (Marketing, 30_000m),
        ]);

        summary.Total.ShouldBe(478_000m);
        summary
            .ByCategory.Select(c => (c.CategoryId, c.Amount, c.SharePercent))
            .ShouldBe([
                (Personnel, 310_000m, 64),
                (Contractor, 92_000m, 19),
                (Office, 46_000m, 9),
                (Marketing, 30_000m, 6),
            ]);
        // Aşağı yuvarlama: paylar toplamı 100'den az olabilir.
        summary.ByCategory.Sum(c => c.SharePercent).ShouldBe(98);
    }

    [Fact]
    public void Of_CentsSummedBeforeRounding()
    {
        var summary = ExpenseSummary.Of([
            (Personnel, 85_000.50m),
            (Personnel, 0.25m),
            (Office, 0.25m),
        ]);
        summary.Total.ShouldBe(85_001.00m);
        ExpenseAmount.Whole(summary.Total).ShouldBe(85_001m);
        summary.ByCategory[0].Amount.ShouldBe(85_000.75m);
        summary.ByCategory[0].SharePercent.ShouldBe(99);
        summary.ByCategory[1].SharePercent.ShouldBe(0);
    }

    [Fact]
    public void Of_Empty()
    {
        var summary = ExpenseSummary.Of([]);
        summary.Total.ShouldBe(0m);
        summary.ByCategory.ShouldBeEmpty();
    }

    [Fact]
    public void Of_SingleCategory_HundredPercent() =>
        ExpenseSummary.Of([(Office, 1m)]).ByCategory.Single().SharePercent.ShouldBe(100);
}
