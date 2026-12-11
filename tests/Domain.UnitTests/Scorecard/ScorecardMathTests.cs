using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Scorecard;

namespace CompanyScorecard.Domain.UnitTests.Scorecard;

/// <summary>
/// Spec 0016 — AC-1 (oran aşağı yuvarlanır, kalan ve aşılan kuruşlu toplamlardan), AC-7 (fark: eksik, fazla,
/// hedefe eşit, hedefsiz ay; kuruşlu toplam kuruşsuz <see cref="MidpointRounding.AwayFromZero"/>), AC-5
/// (pencere: son 6 ay ve ileri 3 ay, yıl sınırı). Plan R2, R3.
/// </summary>
public sealed class ScorecardMathTests
{
    public static TheoryData<decimal, decimal?, int?, decimal?, decimal?> ProgressCases =>
        new()
        {
            // AC-1 örneği: ₺135.000 / ₺450.000 → %30 · kalan ₺315.000.
            { 135_000m, 450_000m, 30, 315_000m, null },
            // %99,6 → %99 (aşağı).
            { 448_200m, 450_000m, 99, 1_800m, null },
            // %100 yalnız hedef tutunca: kalan 0, aşılan yok.
            { 450_000m, 450_000m, 100, 0m, null },
            // Kuruşla hedefin altında kalan %99'dur.
            { 449_999.99m, 450_000m, 99, 0.01m, null },
            // Hedef aşıldı: %112 · ₺54.000 aşıldı.
            { 504_000m, 450_000m, 112, null, 54_000m },
            // Gerçekleşme yok: %0, kalan hedefin tamamı.
            { 0m, 450_000m, 0, 450_000m, null },
            // Hedef yok: oran, kalan ve aşılan yok.
            { 135_000m, null, null, null, null },
            { 0m, null, null, null, null },
        };

    [Theory]
    [MemberData(nameof(ProgressCases))]
    public void ScorecardMath_Progress(
        decimal actual,
        decimal? target,
        int? percent,
        decimal? remaining,
        decimal? exceeded
    )
    {
        var progress = ScorecardMath.Progress(actual, target);

        progress.Percent.ShouldBe(percent);
        progress.Remaining.ShouldBe(remaining);
        progress.Exceeded.ShouldBe(exceeded);
    }

    [Fact]
    public void ScorecardMath_Progress_ZeroTarget_Rejected() =>
        Should.Throw<ArgumentOutOfRangeException>(() => ScorecardMath.Progress(1m, 0m));

    [Fact]
    public void ScorecardMath_Difference()
    {
        // Planlı gelir hedefin altında: ₺80.000 eksik.
        ScorecardMath
            .Difference(320_000m, 400_000m)
            .ShouldBe(new ScorecardDifference(ScorecardDifferenceDirection.Short, 80_000m));

        // Üstünde: ₺20.000 fazla.
        ScorecardMath
            .Difference(420_000m, 400_000m)
            .ShouldBe(new ScorecardDifference(ScorecardDifferenceDirection.Over, 20_000m));

        // Eşit: "Hedefe eşit", tutar 0.
        ScorecardMath
            .Difference(400_000m, 400_000m)
            .ShouldBe(new ScorecardDifference(ScorecardDifferenceDirection.Equal, 0m));

        // Hedef yok: fark yok ("—").
        ScorecardMath.Difference(320_000m, null).ShouldBeNull();
        ScorecardMath.Difference(0m, null).ShouldBeNull();

        // Kuruşlu toplamdan: ₺400.000,50 planlı, ₺400.000 hedef → ₺0,50 fazla → kuruşsuz ₺1 (AwayFromZero).
        var cents = ScorecardMath.Difference(400_000.50m, 400_000m)!;
        cents.ShouldBe(new ScorecardDifference(ScorecardDifferenceDirection.Over, 0.50m));
        ScorecardMath.Whole(cents.Amount).ShouldBe(1m);

        // Kuruşsuz gösterim: yarım yukarı (sıfırdan uzağa), yarımdan az aşağı.
        ScorecardMath.Whole(0.50m).ShouldBe(1m);
        ScorecardMath.Whole(2.50m).ShouldBe(3m);
        ScorecardMath.Whole(417_004.17m).ShouldBe(417_004m);
        ScorecardMath.Whole(0.49m).ShouldBe(0m);
    }

    [Fact]
    public void ScorecardMath_Window_NewYearBoundary()
    {
        // Aralık 2026: Temmuz–Aralık 2026, projeksiyon Ocak–Mart 2027.
        var december = ScorecardMath.Window(new DateOnly(2026, 12, 11));
        december.ThisMonth.ShouldBe(new Period(2026, 12));
        december
            .Months.Select(p => p.ToString())
            .ShouldBe(["2026-07", "2026-08", "2026-09", "2026-10", "2026-11", "2026-12"]);
        december.Projection.Select(p => p.ToString()).ShouldBe(["2027-01", "2027-02", "2027-03"]);

        // 1 Ocak 2027 (İstanbul): Ağustos 2026–Ocak 2027, projeksiyon Şubat–Nisan 2027.
        var newYear = ScorecardMath.Window(new DateOnly(2027, 1, 1));
        newYear.ThisMonth.ShouldBe(new Period(2027, 1));
        newYear
            .Months.Select(p => p.ToString())
            .ShouldBe(["2026-08", "2026-09", "2026-10", "2026-11", "2026-12", "2027-01"]);
        newYear.Projection.Select(p => p.ToString()).ShouldBe(["2027-02", "2027-03", "2027-04"]);

        // Yıl sonu: 31 Aralık 2026 hâlâ Aralık penceresidir.
        ScorecardMath.Window(new DateOnly(2026, 12, 31)).Months.ShouldBe(december.Months);

        // Haziran: pencere yıl içinde, projeksiyon yıl içinde.
        var june = ScorecardMath.Window(new DateOnly(2026, 6, 30));
        june.Months.Select(p => p.ToString())
            .ShouldBe(["2026-01", "2026-02", "2026-03", "2026-04", "2026-05", "2026-06"]);
        june.Projection.Select(p => p.ToString()).ShouldBe(["2026-07", "2026-08", "2026-09"]);

        // Ekim: projeksiyon yılı aşar (Kasım, Aralık, Ocak).
        ScorecardMath
            .Window(new DateOnly(2026, 10, 1))
            .Projection.Select(p => p.ToString())
            .ShouldBe(["2026-11", "2026-12", "2027-01"]);
    }
}
