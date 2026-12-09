using System.Globalization;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Jobs;

namespace CompanyScorecard.Domain.UnitTests.Jobs;

/// <summary>
/// Spec 0011 — AC-5 (tek seferlik), AC-6 (N eşit taksit: sınırlar, kuruş farkı son taksitte, en az
/// ₺0,01, Σ = sözleşme tutarı sınır tablosu ve 1.000 tohumlu rastgele tutarla) ve AC-7 (başlangıç dönemi
/// sınırları, yıl geçişi, geçen ay). Plan R1: dağıtım yalnız domain'de, <c>decimal</c>, <c>AwayFromZero</c>.
/// </summary>
public sealed class AllocationTests
{
    private static readonly DateOnly WonDate = new(2026, 12, 6);
    private static readonly Period WinMonth = new(2026, 12);

    [Fact]
    public void OneTime_SingleLine()
    {
        var plan = Allocation.Plan(
            1_250_000.50m,
            AllocationTemplate.OneTime,
            null,
            WinMonth,
            WonDate
        );

        plan.IsValid.ShouldBeTrue();
        plan.Lines.ShouldBe([new AllocationLine(WinMonth, 1_250_000.50m)]);
        plan.Total.ShouldBe(1_250_000.50m);

        // Taksit sayısı tek seferlikte dikkate alınmaz; başlangıç dönemi seçilebilir.
        var later = Allocation.Plan(
            0.01m,
            AllocationTemplate.OneTime,
            7,
            WinMonth.AddMonths(3),
            WonDate
        );
        later.Lines.ShouldBe([new AllocationLine(new Period(2027, 3), 0.01m)]);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(12)]
    public void EqualInstallments_CountBoundary_Accepted(int count)
    {
        var plan = Allocation.Plan(
            1_000m,
            AllocationTemplate.EqualInstallments,
            count,
            WinMonth,
            WonDate
        );

        plan.IsValid.ShouldBeTrue();
        plan.Lines.Count.ShouldBe(count);
        plan.Lines.Select(l => l.Period)
            .ShouldBe(Enumerable.Range(0, count).Select(WinMonth.AddMonths));
        plan.Total.ShouldBe(1_000m);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(13)]
    [InlineData(0)]
    [InlineData(-2)]
    [InlineData(null)]
    public void EqualInstallments_CountOutOfRange_Rejected(int? count)
    {
        var plan = Allocation.Plan(
            1_000m,
            AllocationTemplate.EqualInstallments,
            count,
            WinMonth,
            WonDate
        );

        plan.IsValid.ShouldBeFalse();
        plan.Errors.ShouldBe([AllocationError.InstallmentsOutOfRange]);
        plan.Lines.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("1250000.50", 3, new[] { "416666.83", "416666.83", "416666.84" })]
    [InlineData("200.00", 3, new[] { "66.67", "66.67", "66.66" })]
    [InlineData("0.05", 5, new[] { "0.01", "0.01", "0.01", "0.01", "0.01" })]
    [InlineData("100.00", 6, new[] { "16.67", "16.67", "16.67", "16.67", "16.67", "16.65" })]
    [InlineData("10.00", 4, new[] { "2.50", "2.50", "2.50", "2.50" })]
    public void EqualInstallments_Examples_LastTakesCentDifference(
        string amount,
        int count,
        string[] expected
    )
    {
        var plan = Allocation.Plan(
            Money(amount),
            AllocationTemplate.EqualInstallments,
            count,
            WinMonth,
            WonDate
        );

        plan.IsValid.ShouldBeTrue();
        plan.Lines.Select(l => l.Amount).ShouldBe(expected.Select(Money));
        plan.Total.ShouldBe(Money(amount));
    }

    [Theory]
    [InlineData("0.05", 6)]
    [InlineData("0.05", 7)]
    [InlineData("0.03", 4)]
    [InlineData("0.01", 2)]
    public void EqualInstallments_InstallmentBelowOneCent_Rejected(string amount, int count)
    {
        var plan = Allocation.Plan(
            Money(amount),
            AllocationTemplate.EqualInstallments,
            count,
            WinMonth,
            WonDate
        );

        plan.Errors.ShouldBe([AllocationError.InstallmentBelowMinimum]);
        plan.Lines.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(12, true)]
    [InlineData(-1, false)]
    [InlineData(13, false)]
    public void StartPeriod_Bounds_WinMonthToTwelveAhead(int offset, bool accepted)
    {
        var start = WinMonth.AddMonths(offset);

        foreach (
            var (template, count) in new (AllocationTemplate, int?)[]
            {
                (AllocationTemplate.OneTime, null),
                (AllocationTemplate.EqualInstallments, 3),
            }
        )
        {
            var plan = Allocation.Plan(900m, template, count, start, WonDate);
            plan.IsValid.ShouldBe(accepted);
            if (accepted)
            {
                plan.Lines[0].Period.ShouldBe(start);
            }
            else
            {
                plan.Errors.ShouldBe([
                    offset < 0
                        ? AllocationError.StartBeforeWinMonth
                        : AllocationError.StartTooFarAhead,
                ]);
            }
        }
    }

    [Fact]
    public void StartPeriod_AndCountInvalid_BothReported()
    {
        var plan = Allocation.Plan(
            900m,
            AllocationTemplate.EqualInstallments,
            13,
            WinMonth.AddMonths(-1),
            WonDate
        );

        plan.Errors.ShouldBe([
            AllocationError.InstallmentsOutOfRange,
            AllocationError.StartBeforeWinMonth,
        ]);
    }

    [Fact]
    public void EqualInstallments_YearCrossover_ConsecutiveMonths()
    {
        var plan = Allocation.Plan(
            300m,
            AllocationTemplate.EqualInstallments,
            3,
            new Period(2026, 11),
            new DateOnly(2026, 11, 30)
        );

        plan.Lines.Select(l => l.Period.ToString()).ShouldBe(["2026-11", "2026-12", "2027-01"]);
    }

    [Fact]
    public void StartPeriod_PreviousMonthWin_PreviousMonthAllowed()
    {
        var previousMonthWin = new DateOnly(2026, 11, 28);

        Allocation.DefaultStartPeriod(previousMonthWin).ShouldBe(new Period(2026, 11));
        var plan = Allocation.Plan(
            100m,
            AllocationTemplate.OneTime,
            null,
            new Period(2026, 11),
            previousMonthWin
        );
        plan.IsValid.ShouldBeTrue();
        plan.Lines.Single().Period.ShouldBe(new Period(2026, 11));

        Allocation
            .Plan(100m, AllocationTemplate.OneTime, null, new Period(2026, 10), previousMonthWin)
            .Errors.ShouldBe([AllocationError.StartBeforeWinMonth]);
        Allocation
            .Plan(100m, AllocationTemplate.OneTime, null, new Period(2027, 11), previousMonthWin)
            .IsValid.ShouldBeTrue();
        Allocation
            .Plan(100m, AllocationTemplate.OneTime, null, new Period(2027, 12), previousMonthWin)
            .Errors.ShouldBe([AllocationError.StartTooFarAhead]);
    }

    [Theory]
    [InlineData("0.01")]
    [InlineData("0.02")]
    [InlineData("0.11")]
    [InlineData("0.12")]
    [InlineData("0.13")]
    [InlineData("1.00")]
    [InlineData("99.99")]
    [InlineData("100.00")]
    [InlineData("333.33")]
    [InlineData("1000.01")]
    [InlineData("1250000.50")]
    [InlineData("999999999999.99")]
    public void Plan_BoundaryTable_SumEqualsContractAmount(string amount)
    {
        var value = Money(amount);
        AssertSumInvariant(value, AllocationTemplate.OneTime, null);
        for (var count = Allocation.MinInstallments; count <= Allocation.MaxInstallments; count++)
        {
            AssertSumInvariant(value, AllocationTemplate.EqualInstallments, count);
        }
    }

    [Fact]
    public void Plan_SeededRandomAmounts_SumEqualsContractAmount()
    {
        var random = new Random(20261209);
        var checkedPlans = 0;
        for (var i = 0; i < 1000; i++)
        {
            // Hane sayısı da rastgele: küçük ve büyük tutarlar birlikte.
            var digits = random.Next(1, 15);
            var cents = random.NextInt64(1, (long)Math.Pow(10, digits));
            var amount = Math.Min(cents / 100m, 999_999_999_999.99m);
            var count = random.Next(Allocation.MinInstallments, Allocation.MaxInstallments + 1);
            AssertSumInvariant(amount, AllocationTemplate.EqualInstallments, count);
            AssertSumInvariant(amount, AllocationTemplate.OneTime, null);
            checkedPlans++;
        }

        checkedPlans.ShouldBe(1000);
    }

    [Fact]
    public void Plan_InvalidContractAmount_Throws()
    {
        Should.Throw<ArgumentOutOfRangeException>(() =>
            Allocation.Plan(0m, AllocationTemplate.OneTime, null, WinMonth, WonDate)
        );
        Should.Throw<ArgumentOutOfRangeException>(() =>
            Allocation.Plan(1.005m, AllocationTemplate.OneTime, null, WinMonth, WonDate)
        );
        Should.Throw<ArgumentOutOfRangeException>(() =>
            Allocation.Plan(10m, (AllocationTemplate)9, null, WinMonth, WonDate)
        );
    }

    /// <summary>
    /// Geçerli planda: Σ = tutar, satırlar ardışık, ilk N−1 eşit ve <c>AwayFromZero</c> payı, her satır
    /// ≥ 0,01 ve iki ondalık. Geçersiz planda (çok küçük tutar) yalnız "en az ₺0,01" hatası ve satır yok.
    /// </summary>
    private static void AssertSumInvariant(decimal amount, AllocationTemplate template, int? count)
    {
        var plan = Allocation.Plan(amount, template, count, WinMonth, WonDate);
        var lineCount = Allocation.LineCount(template, count);
        var share = Math.Round(amount / lineCount, 2, MidpointRounding.AwayFromZero);
        var feasible =
            share >= Allocation.MinimumInstallment
            && share * (lineCount - 1) <= amount - Allocation.MinimumInstallment;
        if (!feasible && lineCount > 1)
        {
            plan.Errors.ShouldBe([AllocationError.InstallmentBelowMinimum], $"{amount}/{count}");
            plan.Lines.ShouldBeEmpty();
            return;
        }

        plan.IsValid.ShouldBeTrue($"{amount}/{count}");
        plan.Lines.Count.ShouldBe(lineCount);
        plan.Lines.Sum(l => l.Amount).ShouldBe(amount, $"{amount}/{count}");
        plan.Total.ShouldBe(amount);
        plan.Lines.Select(l => l.Period)
            .ShouldBe(Enumerable.Range(0, lineCount).Select(WinMonth.AddMonths));
        plan.Lines.Take(lineCount - 1).ShouldAllBe(l => l.Amount == share);
        plan.Lines.ShouldAllBe(l =>
            l.Amount >= Allocation.MinimumInstallment && decimal.Round(l.Amount, 2) == l.Amount
        );
    }

    private static decimal Money(string invariant) =>
        decimal.Parse(invariant, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
}
