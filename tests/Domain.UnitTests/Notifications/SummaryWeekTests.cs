using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Notifications;

namespace CompanyScorecard.Domain.UnitTests.Notifications;

/// <summary>
/// Spec 0038 — AC-2 (Req 1, 4, 8): pencere kurum saatine göre pazartesi 08:00 ≤ t &lt; 12:00; geçen hafta pazartesi
/// – pazar; ayın ilk haftası pazartesinin ayın 1–7. günü olması; 08:00 dışında hazırlanan e-posta "itibarıyla".
/// </summary>
public sealed class SummaryWeekTests
{
    private static readonly TimeSpan Istanbul = TimeSpan.FromHours(3);

    [Theory]
    [InlineData(2026, 12, 21, 7, 59, 59, false)]
    [InlineData(2026, 12, 21, 8, 0, 0, true)]
    [InlineData(2026, 12, 21, 11, 30, 0, true)]
    [InlineData(2026, 12, 21, 11, 59, 59, true)]
    [InlineData(2026, 12, 21, 12, 0, 0, false)]
    [InlineData(2026, 12, 21, 12, 1, 0, false)]
    [InlineData(2026, 12, 22, 8, 0, 0, false)]
    [InlineData(2026, 12, 20, 9, 0, 0, false)]
    public void SummaryWeek_Window_Bounds(
        int year,
        int month,
        int day,
        int hour,
        int minute,
        int second,
        bool inWindow
    )
    {
        var local = new DateTimeOffset(year, month, day, hour, minute, second, Istanbul);

        var week = SummaryWeek.InWindow(local);

        if (inWindow)
        {
            week.ShouldNotBeNull();
            week.Value.Monday.ShouldBe(new DateOnly(2026, 12, 21));
        }
        else
        {
            week.ShouldBeNull();
        }
    }

    [Fact]
    public void SummaryWeek_PreviousWeek_MondayToSunday()
    {
        var week = new SummaryWeek(new DateOnly(2026, 12, 21));

        week.PreviousWeekStart.ShouldBe(new DateOnly(2026, 12, 14));
        week.PreviousWeekEnd.ShouldBe(new DateOnly(2026, 12, 20));
        week.ThisMonth.ShouldBe(new Period(2026, 12));
    }

    [Theory]
    [InlineData(2026, 12, 7, true, 2026, 11)]
    [InlineData(2026, 12, 14, false, 2026, 11)]
    [InlineData(2027, 1, 4, true, 2026, 12)]
    [InlineData(2026, 11, 30, false, 2026, 10)]
    public void SummaryWeek_FirstWeekOfMonth_PreviousMonth(
        int year,
        int month,
        int day,
        bool firstWeek,
        int previousYear,
        int previousMonth
    )
    {
        var week = new SummaryWeek(new DateOnly(year, month, day));

        week.IsFirstWeekOfMonth.ShouldBe(firstWeek);
        week.PreviousMonth.ShouldBe(new Period(previousYear, previousMonth));
    }

    [Fact]
    public void SummaryWeek_NotMonday_Rejected() =>
        Should.Throw<ArgumentException>(() => new SummaryWeek(new DateOnly(2026, 12, 22)));

    [Theory]
    [InlineData(8, 0, 0, true)]
    [InlineData(8, 0, 59, true)]
    [InlineData(8, 1, 0, false)]
    [InlineData(9, 0, 0, false)]
    [InlineData(11, 30, 0, false)]
    public void SummaryWeek_IsOnTime_OnlyAt0800(int hour, int minute, int second, bool onTime) =>
        SummaryWeek
            .IsOnTime(new DateTimeOffset(2026, 12, 21, hour, minute, second, Istanbul))
            .ShouldBe(onTime);

    [Fact]
    public void SummaryWeek_LocalTime_FollowsTimeZone()
    {
        // 05:00 UTC: İstanbul'da 08:00 (pencere açık), Londra'da 05:00 (kapalı).
        var instant = new DateTimeOffset(2026, 12, 21, 5, 0, 0, TimeSpan.Zero);

        SummaryWeek.InWindow(SummaryWeek.LocalTime(instant, "Europe/Istanbul")).ShouldNotBeNull();
        SummaryWeek.InWindow(SummaryWeek.LocalTime(instant, "Europe/London")).ShouldBeNull();
        SummaryWeek
            .InWindow(SummaryWeek.LocalTime(instant.AddHours(3), "Europe/London"))
            .ShouldNotBeNull();
    }

    [Fact]
    public void SummaryWeek_StartOfDay_LocalMidnight()
    {
        SummaryWeek
            .StartOfDay(new DateOnly(2026, 12, 21), "Europe/Istanbul")
            .ShouldBe(new DateTimeOffset(2026, 12, 20, 21, 0, 0, TimeSpan.Zero));
        SummaryWeek
            .StartOfDay(new DateOnly(2026, 12, 21), "Europe/London")
            .ShouldBe(new DateTimeOffset(2026, 12, 21, 0, 0, 0, TimeSpan.Zero));
    }
}
