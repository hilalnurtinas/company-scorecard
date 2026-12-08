using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.Domain.UnitTests.Quotes;

/// <summary>
/// Spec 0007, Req 9 (AC-8): yaş takvim günü farkıdır (bugün gönderilen 0); ortalama tam güne yarım
/// yukarı yuvarlanır; açık teklif yoksa yok.
/// </summary>
public sealed class QuoteAgeTests
{
    private static readonly DateOnly Today = new(2026, 12, 6);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(10, 10)]
    [InlineData(400, 400)]
    public void Days_CalendarDifference(int daysAgo, int expected) =>
        QuoteAge.Days(Today.AddDays(-daysAgo), Today).ShouldBe(expected);

    [Fact]
    public void Days_AcrossMonthAndYear_CalendarDays()
    {
        QuoteAge.Days(new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 1)).ShouldBe(1);
        QuoteAge.Days(new DateOnly(2025, 12, 31), new DateOnly(2026, 1, 1)).ShouldBe(1);
        QuoteAge.Days(new DateOnly(2024, 2, 28), new DateOnly(2024, 3, 1)).ShouldBe(2);
    }

    [Fact]
    public void AverageDays_KnownAges_Rounded()
    {
        Average(3, 4, 10)
            .ShouldBe(
                6
            ) /* 17/3 = 5,67 → 6 */
        ;
        Average(2, 3)
            .ShouldBe(
                3
            ) /* 2,5 → 3 (yarım yukarı) */
        ;
        Average(1, 2)
            .ShouldBe(
                2
            ) /* 1,5 → 2 */
        ;
        Average(1, 1, 2)
            .ShouldBe(
                1
            ) /* 1,33 → 1 */
        ;
        Average(0).ShouldBe(0);
        Average(12).ShouldBe(12);
    }

    [Fact]
    public void AverageDays_NoOpenQuotes_Null() => QuoteAge.AverageDays([], Today).ShouldBeNull();

    private static int? Average(params int[] ages) =>
        QuoteAge.AverageDays(ages.Select(a => Today.AddDays(-a)), Today);
}
