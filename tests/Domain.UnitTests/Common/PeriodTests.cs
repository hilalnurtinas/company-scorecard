using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.UnitTests.Common;

public sealed class PeriodTests
{
    [Theory]
    [InlineData("2026-01", 2026, 1)]
    [InlineData("2026-12", 2026, 12)]
    [InlineData("2000-07", 2000, 7)]
    public void Parse_ValidValue_ReturnsYearAndMonth(string value, int year, int month)
    {
        var period = Period.Parse(value);

        period.Year.ShouldBe(year);
        period.Month.ShouldBe(month);
        period.ToString().ShouldBe(value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("2026-13")]
    [InlineData("2026-00")]
    [InlineData("2026-1")]
    [InlineData("26-01")]
    [InlineData("2026/01")]
    [InlineData("1999-12")]
    [InlineData("2026-01-15")]
    [InlineData("+026-01")]
    [InlineData("２０２６-01")]
    public void TryParse_InvalidValue_ReturnsFalse(string value)
    {
        Period.TryParse(value, out _).ShouldBeFalse();
        Should.Throw<FormatException>(() => Period.Parse(value));
    }

    [Fact]
    public void Constructor_MonthOutOfRange_Throws()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new Period(2026, 13));
        Should.Throw<ArgumentOutOfRangeException>(() => new Period(2026, 0));
    }

    [Theory]
    [InlineData("2026-01", 1, "2026-02")]
    [InlineData("2026-12", 1, "2027-01")]
    [InlineData("2026-01", -1, "2025-12")]
    [InlineData("2026-03", 24, "2028-03")]
    [InlineData("2026-01", 0, "2026-01")]
    public void AddMonths_CrossesYearBoundaries_ReturnsCalendarMonth(
        string start,
        int months,
        string expected
    )
    {
        Period.Parse(start).AddMonths(months).ToString().ShouldBe(expected);
    }

    [Fact]
    public void FromDate_EndOfMonth_ReturnsSameMonthNotNext()
    {
        // Ay sonu tuzağı: dönem gün değil aydır (31 Ocak → 2026-01, 28 Şubat → 2026-02).
        Period.FromDate(new DateOnly(2026, 1, 31)).ToString().ShouldBe("2026-01");
        Period
            .FromDate(new DateOnly(2026, 1, 31))
            .AddMonths(1)
            .LastDay.ShouldBe(new DateOnly(2026, 2, 28));
        Period.Parse("2028-02").LastDay.ShouldBe(new DateOnly(2028, 2, 29));
    }

    [Fact]
    public void Compare_OrdersChronologically()
    {
        var periods = new[]
        {
            Period.Parse("2026-02"),
            Period.Parse("2025-12"),
            Period.Parse("2026-01"),
        };

        periods.Order().Select(p => p.ToString()).ShouldBe(["2025-12", "2026-01", "2026-02"]);
        (Period.Parse("2025-12") < Period.Parse("2026-01")).ShouldBeTrue();
        Period.Parse("2026-01").ShouldBe(new Period(2026, 1));
    }
}
