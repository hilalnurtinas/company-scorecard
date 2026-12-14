using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Jobs;

namespace CompanyScorecard.Domain.UnitTests.Jobs;

/// <summary>
/// Spec 0012 — AC-5 (BR-7, plan R3): GECİKTİ saklanmaz, hesaplanır; bu ayın satırı BEKLİYOR; geçen ayın
/// satırı ayın 1'inde 1 g, 9'unda 9 g; ay sonu–ay başı geçişi kurumun saat dilimine göre (İstanbul'da
/// 1 Aralık 00:30 = gecikmiş, UTC'de hâlâ 30 Kasım); kısmi tahsilattan kalan geçmiş dönem satırı hemen
/// GECİKTİ.
/// </summary>
public sealed class RevenueLineStateTests
{
    private static readonly Period November = new(2026, 11);

    [Theory]
    [InlineData(2026, 12, 1, 1)]
    [InlineData(2026, 12, 9, 9)]
    [InlineData(2026, 12, 31, 31)]
    [InlineData(2027, 1, 1, 32)]
    public void Of_PastPeriodPending_OverdueWithDays(int year, int month, int day, int days)
    {
        var state = RevenueLineState.Of(
            RevenueLineStatus.Pending,
            November,
            new DateOnly(year, month, day)
        );

        state.ShouldBe(new RevenueLineState(RevenueLineDisplayStatus.Overdue, days));
    }

    [Theory]
    [InlineData(2026, 11, 1)]
    [InlineData(2026, 11, 30)]
    [InlineData(2026, 10, 15)]
    public void Of_CurrentOrFuturePeriod_Pending(int year, int month, int day)
    {
        RevenueLineState
            .Of(RevenueLineStatus.Pending, November, new DateOnly(year, month, day))
            .ShouldBe(new RevenueLineState(RevenueLineDisplayStatus.Pending, null));
    }

    [Fact]
    public void Of_Collected_NeverOverdue()
    {
        RevenueLineState
            .Of(RevenueLineStatus.Collected, November, new DateOnly(2027, 3, 1))
            .ShouldBe(new RevenueLineState(RevenueLineDisplayStatus.Collected, null));
    }

    [Fact]
    public void Of_IstanbulDayBoundary_UsesOrganizationTimeZone()
    {
        // 30 Kasım 20:59 UTC = 23:59 İstanbul: hâlâ Kasım, satır BEKLİYOR.
        var lastMinute = OrganizationClock.Today(
            new DateTimeOffset(2026, 11, 30, 20, 59, 0, TimeSpan.Zero)
        );
        lastMinute.ShouldBe(new DateOnly(2026, 11, 30));
        RevenueLineState
            .Of(RevenueLineStatus.Pending, November, lastMinute)
            .Status.ShouldBe(RevenueLineDisplayStatus.Pending);

        // 30 Kasım 21:30 UTC = 1 Aralık 00:30 İstanbul: UTC'de hâlâ 30 Kasım, kurumda Aralık — gecikmiş.
        var instant = new DateTimeOffset(2026, 11, 30, 21, 30, 0, TimeSpan.Zero);
        DateOnly.FromDateTime(instant.UtcDateTime).ShouldBe(new DateOnly(2026, 11, 30));
        var today = OrganizationClock.Today(instant);
        today.ShouldBe(new DateOnly(2026, 12, 1));
        RevenueLineState
            .Of(RevenueLineStatus.Pending, November, today)
            .ShouldBe(new RevenueLineState(RevenueLineDisplayStatus.Overdue, 1));
    }

    [Fact]
    public void Of_RemainderOfPastPeriod_OverdueImmediately()
    {
        var job = RevenueLineCollectTests.NewJob(300m, 3);
        var line = job.Lines[0];
        line.Period.ShouldBe(November);
        var today = new DateOnly(2026, 12, 9);
        RevenueLineState
            .Of(line.Status, line.Period, today)
            .ShouldBe(new RevenueLineState(RevenueLineDisplayStatus.Overdue, 9));

        var remainder = line.Collect(
            40m,
            today,
            null,
            Guid.CreateVersion7(),
            new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.Zero),
            today,
            new DateOnly(2026, 11, 5)
        );

        remainder.ShouldNotBeNull();
        RevenueLineState
            .Of(line.Status, line.Period, today)
            .Status.ShouldBe(RevenueLineDisplayStatus.Collected);
        RevenueLineState
            .Of(remainder.Status, remainder.Period, today)
            .ShouldBe(new RevenueLineState(RevenueLineDisplayStatus.Overdue, 9));
    }

    /// <summary>
    /// Spec 0031 — AC-3 (Req 6): iptal edilmiş işin tahsil edilmemiş satırı İPTAL görünür, GECİKTİ hesaplanmaz
    /// (gün yok); tahsil edilmiş satırı TAHSİL EDİLDİ kalır; AKTİF ve tamamlanmış işte kural değişmez.
    /// </summary>
    [Fact]
    public void RevenueLineState_CancelledJobPending_IsCancelled()
    {
        var today = new DateOnly(2026, 12, 9);
        foreach (var period in new[] { November, new Period(2026, 12), new Period(2027, 3) })
        {
            RevenueLineState
                .Of(RevenueLineStatus.Pending, period, today, JobStatus.Cancelled)
                .ShouldBe(new RevenueLineState(RevenueLineDisplayStatus.Cancelled, null));
        }

        RevenueLineState
            .Of(RevenueLineStatus.Collected, November, today, JobStatus.Cancelled)
            .ShouldBe(new RevenueLineState(RevenueLineDisplayStatus.Collected, null));
        RevenueLineState
            .Of(RevenueLineStatus.Pending, November, today, JobStatus.Active)
            .ShouldBe(new RevenueLineState(RevenueLineDisplayStatus.Overdue, 9));
        RevenueLineState
            .Of(RevenueLineStatus.Collected, November, today, JobStatus.Completed)
            .ShouldBe(new RevenueLineState(RevenueLineDisplayStatus.Collected, null));
    }

    [Fact]
    public void RevenueLine_NoStoredOverdueField()
    {
        Enum.GetNames<RevenueLineStatus>().ShouldBe(["Pending", "Collected"]);
        typeof(RevenueLine)
            .GetProperties()
            .Select(p => p.Name)
            .ShouldNotContain(n => n.Contains("Overdue", StringComparison.OrdinalIgnoreCase));
    }
}
