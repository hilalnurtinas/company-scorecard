using CompanyScorecard.Domain.Targets;

namespace CompanyScorecard.Domain.UnitTests.Targets;

/// <summary>
/// Spec 0015 — AC-2 (ay → çeyrek → yıl; boş ay toplama girmez; hiç hedef yoksa "—"; elle çeyrek yılı
/// değiştirmez) ve AC-3 (elle çeyrek hedefi, fark ve yön); plan R1: tohumlu rastgele kombinasyonlar
/// bağımsız bir toplamla karşılaştırılır.
/// </summary>
public sealed class TargetRollupTests
{
    [Fact]
    public void TargetRollup_MonthsQuartersYear()
    {
        // Mockup: Tem–Ara hedefli, ilk yarı boş.
        decimal?[] months =
        [
            null,
            null,
            null,
            null,
            null,
            null,
            300_000m,
            300_000m,
            350_000m,
            350_000m,
            400_000m,
            450_000m,
        ];
        var rollup = TargetRollup.Calculate(months, [null, null, null, null]);

        rollup.Quarters.Select(q => q.Quarter).ShouldBe([1, 2, 3, 4]);
        rollup.Quarters.Select(q => q.Target).ShouldBe([null, null, 950_000m, 1_200_000m]);
        rollup.Quarters.Select(q => q.MonthsTotal).ShouldBe([null, null, 950_000m, 1_200_000m]);
        rollup.Quarters.ShouldAllBe(q => q.Manual == null && q.Difference == null);
        rollup.Quarters.ShouldAllBe(q => q.Direction == null);
        rollup.Year.ShouldBe(2_150_000m);

        // Hedefi olmayan ay toplama girmez: tek ay hedefli çeyrek o aydır.
        var single = TargetRollup.Calculate(
            [null, 5m, null, null, null, null, null, null, null, null, null, null],
            [null, null, null, null]
        );
        single.Quarters[0].Target.ShouldBe(5m);
        single.Quarters[1].Target.ShouldBeNull();
        single.Year.ShouldBe(5m);

        // Hiç hedef yok: çeyrekler ve yıl "—".
        var empty = TargetRollup.Calculate(new decimal?[12], new decimal?[4]);
        empty.Quarters.ShouldAllBe(q => q.Target == null && q.MonthsTotal == null);
        empty.Year.ShouldBeNull();

        // Elle çeyrek yılı değiştirmez; ay hedefi olmayan yılda elle çeyrek olsa da yıl "—".
        var manualOnly = TargetRollup.Calculate(new decimal?[12], [null, null, null, 1_300_000m]);
        manualOnly.Quarters[3].Target.ShouldBe(1_300_000m);
        manualOnly.Quarters[3].MonthsTotal.ShouldBeNull();
        manualOnly.Quarters[3].Difference.ShouldBeNull();
        manualOnly.Year.ShouldBeNull();

        Should.Throw<ArgumentException>(() =>
            TargetRollup.Calculate(new decimal?[11], new decimal?[4])
        );
        Should.Throw<ArgumentException>(() =>
            TargetRollup.Calculate(new decimal?[12], new decimal?[3])
        );
        TargetRollup.Sum([]).ShouldBeNull();
        TargetRollup.Sum([null, 0m]).ShouldBe(0m);
    }

    [Fact]
    public void TargetRollup_ManualQuarterDifference()
    {
        decimal?[] months =
        [
            null,
            null,
            null,
            100m,
            100m,
            100m,
            300_000m,
            300_000m,
            350_000m,
            350_000m,
            400_000m,
            450_000m,
        ];

        // 4. çeyrek: elle ₺1.300.000, ay toplamı ₺1.200.000 → ₺100.000 düşük (mockup).
        var rollup = TargetRollup.Calculate(months, [null, 250m, 950_000m, 1_300_000m]);
        var q4 = rollup.Quarters[3];
        (q4.Manual, q4.MonthsTotal, q4.Target).ShouldBe((1_300_000m, 1_200_000m, 1_300_000m));
        (q4.Difference, q4.Direction).ShouldBe((100_000m, TargetDifferenceDirection.Lower));

        // 2. çeyrek: ay toplamı (300) elle hedeften (250) yüksek.
        var q2 = rollup.Quarters[1];
        (q2.Target, q2.Difference, q2.Direction).ShouldBe(
            (250m, 50m, TargetDifferenceDirection.Higher)
        );

        // 3. çeyrek: eşit → fark yok.
        var q3 = rollup.Quarters[2];
        (q3.Target, q3.Difference, q3.Direction).ShouldBe((950_000m, null, null));

        // Elle hedefler yılı etkilemez; kaldırılınca çeyrek ay toplamına döner.
        rollup.Year.ShouldBe(2_150_300m);
        var removed = TargetRollup.Calculate(months, [null, null, 950_000m, null]);
        removed.Quarters[3].Target.ShouldBe(1_200_000m);
        removed.Quarters[3].Difference.ShouldBeNull();
        removed.Year.ShouldBe(rollup.Year);
    }

    [Fact]
    public void TargetRollup_RandomCombinations()
    {
        var random = new Random(15_2026);
        for (var run = 0; run < 1_000; run++)
        {
            var months = new decimal?[12];
            var manual = new decimal?[4];
            for (var m = 0; m < 12; m++)
            {
                months[m] = random.Next(3) == 0 ? null : RandomAmount(random);
            }

            for (var q = 0; q < 4; q++)
            {
                manual[q] = random.Next(3) switch
                {
                    0 => RandomAmount(random),
                    // Elle = ay toplamı (fark yok) durumu da üretilir.
                    1 when months.Skip(q * 3).Take(3).Any(v => v != null) => months
                        .Skip(q * 3)
                        .Take(3)
                        .Where(v => v != null)
                        .Sum(v => v!.Value),
                    _ => null,
                };
            }

            var rollup = TargetRollup.Calculate(months, manual);

            // Bağımsız hesap: sayılarla, null sayısı ayrı tutularak.
            var presentAll = months.Where(v => v.HasValue).Select(v => v!.Value).ToList();
            rollup.Year.ShouldBe(presentAll.Count == 0 ? null : presentAll.Sum(), $"tur {run}");
            for (var q = 0; q < 4; q++)
            {
                var present = months
                    .Skip(q * 3)
                    .Take(3)
                    .Where(v => v.HasValue)
                    .Select(v => v!.Value)
                    .ToList();
                decimal? total = present.Count == 0 ? null : present.Sum();
                var quarter = rollup.Quarters[q];
                quarter.MonthsTotal.ShouldBe(total, $"tur {run} Ç{q + 1}");
                quarter.Manual.ShouldBe(manual[q]);
                quarter.Target.ShouldBe(manual[q] ?? total);
                if (manual[q] is { } m && total is { } t && m != t)
                {
                    quarter.Difference.ShouldBe(Math.Abs(m - t));
                    quarter.Direction.ShouldBe(
                        t < m ? TargetDifferenceDirection.Lower : TargetDifferenceDirection.Higher
                    );
                    (
                        t
                        + (quarter.Direction == TargetDifferenceDirection.Lower ? 1 : -1)
                            * quarter.Difference!.Value
                    ).ShouldBe(m);
                }
                else
                {
                    quarter.Difference.ShouldBeNull();
                    quarter.Direction.ShouldBeNull();
                }
            }
        }
    }

    private static decimal RandomAmount(Random random) =>
        random.Next(4) == 0
            ? TargetAmount.Max - random.Next(1_000)
            : random.NextInt64(1, 5_000_000);
}
