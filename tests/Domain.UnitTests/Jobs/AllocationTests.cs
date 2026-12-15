using System.Globalization;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Jobs;

namespace CompanyScorecard.Domain.UnitTests.Jobs;

/// <summary>
/// Spec 0011 — AC-5 (tek seferlik), AC-6 (N eşit taksit: sınırlar, kuruş farkı son taksitte, en az
/// ₺0,01, Σ = sözleşme tutarı sınır tablosu ve 1.000 tohumlu rastgele tutarla) ve AC-7 (başlangıç dönemi
/// sınırları, yıl geçişi, geçen ay). Plan R1: dağıtım yalnız domain'de, <c>decimal</c>, <c>AwayFromZero</c>.
/// Spec 0032 — AC-2, AC-3 (aylık tekrarlı), AC-4, AC-5, AC-6 (elle).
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

    // Spec 0032 AC-2: aylık tekrarlıda her satır tam aylık bedel, sözleşme = bedel × ay.
    [Fact]
    public void Recurring_TwelveMonths_EachLineMonthlyAmount()
    {
        var plan = Allocation.Plan(
            45_000m,
            new AllocationInput(AllocationTemplate.Recurring, 12, WinMonth),
            WonDate
        );

        plan.IsValid.ShouldBeTrue();
        plan.ContractAmount.ShouldBe(540_000m);
        plan.Lines.Select(l => l.Period)
            .ShouldBe(Enumerable.Range(0, 12).Select(WinMonth.AddMonths));
        plan.Lines.Select(l => l.Period.ToString()).Last().ShouldBe("2027-11");
        plan.Lines.ShouldAllBe(l => l.Amount == 45_000m);
        plan.Total.ShouldBe(plan.ContractAmount);
        plan.Difference.ShouldBe(0m);
    }

    // Spec 0032 AC-2: kuruşlu bedelde kuruş farkı oluşmaz.
    [Fact]
    public void Recurring_CentAmount_NoRemainder()
    {
        var plan = Allocation.Plan(
            1_234.57m,
            new AllocationInput(AllocationTemplate.Recurring, 3, WinMonth),
            WonDate
        );

        plan.IsValid.ShouldBeTrue();
        plan.Lines.Select(l => l.Amount).ShouldBe([1_234.57m, 1_234.57m, 1_234.57m]);
        plan.ContractAmount.ShouldBe(3_703.71m);
        plan.Total.ShouldBe(3_703.71m);

        // En büyük teklif tutarı × 24 (AC-3): çarpım tam, yuvarlama yok.
        var max = Allocation.Plan(
            999_999_999_999.99m,
            new AllocationInput(AllocationTemplate.Recurring, 24, WinMonth),
            WonDate
        );
        max.ContractAmount.ShouldBe(23_999_999_999_999.76m);
        max.Total.ShouldBe(max.ContractAmount);
    }

    // Spec 0032 AC-3: 2 ve 24 ay kabul; 1, 25 ve boş reddedilir.
    [Theory]
    [InlineData(2, true)]
    [InlineData(24, true)]
    [InlineData(1, false)]
    [InlineData(25, false)]
    [InlineData(0, false)]
    [InlineData(null, false)]
    public void Recurring_MonthsBounds(int? months, bool accepted)
    {
        var plan = Allocation.Plan(
            100m,
            new AllocationInput(AllocationTemplate.Recurring, months, WinMonth),
            WonDate
        );

        plan.IsValid.ShouldBe(accepted);
        if (accepted)
        {
            plan.Lines.Count.ShouldBe(months!.Value);
            plan.ContractAmount.ShouldBe(100m * months.Value);
        }
        else
        {
            plan.Errors.ShouldBe([AllocationError.MonthsOutOfRange]);
            plan.Lines.ShouldBeEmpty();
        }
    }

    // Spec 0032 AC-3: başlangıç dönemi kazanma ayı ve 12 ay ilerisi kabul; −1 ve +13 reddedilir.
    [Theory]
    [InlineData(0, true)]
    [InlineData(12, true)]
    [InlineData(-1, false)]
    [InlineData(13, false)]
    public void Recurring_StartPeriodBounds(int offset, bool accepted)
    {
        var start = WinMonth.AddMonths(offset);
        var plan = Allocation.Plan(
            100m,
            new AllocationInput(AllocationTemplate.Recurring, 24, start),
            WonDate
        );

        plan.IsValid.ShouldBe(accepted);
        if (accepted)
        {
            plan.Lines[0].Period.ShouldBe(start);
            plan.Lines[^1].Period.ShouldBe(start.AddMonths(23));
        }
        else
        {
            plan.Errors.ShouldBe([
                offset < 0 ? AllocationError.StartBeforeWinMonth : AllocationError.StartTooFarAhead,
            ]);
        }
    }

    // Spec 0032 AC-4: ardışık olmayan dönemler, ters sırada girilir; dönem sırasına dizilir.
    [Fact]
    public void Manual_SortedByPeriod()
    {
        var plan = Manual(
            1_250_000.50m,
            (new Period(2027, 3), 875_000.35m),
            (new Period(2026, 12), 375_000.15m)
        );

        plan.IsValid.ShouldBeTrue();
        plan.ContractAmount.ShouldBe(1_250_000.50m);
        plan.Lines.ShouldBe([
            new AllocationLine(new Period(2026, 12), 375_000.15m),
            new AllocationLine(new Period(2027, 3), 875_000.35m),
        ]);
        plan.Total.ShouldBe(plan.ContractAmount);
        plan.Difference.ShouldBe(0m);
    }

    // Spec 0032 AC-4: tutarın tamamı tek satırda, ileri bir dönemde.
    [Fact]
    public void Manual_SingleLineWholeAmount()
    {
        var plan = Manual(1_250_000.50m, (WinMonth.AddMonths(5), 1_250_000.50m));

        plan.IsValid.ShouldBeTrue();
        plan.Lines.ShouldBe([new AllocationLine(WinMonth.AddMonths(5), 1_250_000.50m)]);
    }

    // Spec 0032 AC-5: toplam ±₺0,01 tutmazsa reddedilir; kalan/fazla işaretli fark, otomatik düzeltme yok.
    [Theory]
    [InlineData("0.01", "0.01")]
    [InlineData("-0.01", "-0.01")]
    [InlineData("500000.20", "500000.20")]
    [InlineData("-100000.00", "-100000.00")]
    public void Manual_TotalMismatch_Rejected(string shift, string difference)
    {
        var contract = 1_250_000.50m;
        var second = 875_000.35m - Signed(shift);
        var plan = Manual(
            contract,
            (new Period(2026, 12), 375_000.15m),
            (new Period(2027, 3), second)
        );

        plan.IsValid.ShouldBeFalse();
        plan.Issues.ShouldBe([new AllocationIssue(AllocationError.TotalMismatch)]);
        plan.Lines.ShouldBeEmpty();
        plan.EnteredTotal.ShouldBe(375_000.15m + second);
        plan.Difference.ShouldBe(Signed(difference));
        plan.EnteredLines.Select(l => l.Period.ToString()).ShouldBe(["2026-12", "2027-03"]);
    }

    // Spec 0032 AC-6: satır sayısı, dönem, tekrar, boş dönem ve tutar sınırları.
    [Fact]
    public void Manual_Bounds()
    {
        // Satır sayısı: 1 ve 24 kabul, 0 ve 25 red.
        Manual(100m, (WinMonth, 100m)).IsValid.ShouldBeTrue();
        var twentyFour = Allocation.Plan(
            24m,
            new AllocationInput(
                AllocationTemplate.Manual,
                null,
                null,
                [
                    .. Enumerable
                        .Range(0, 24)
                        .Select(i => new ManualLineInput(WinMonth.AddMonths(i), 1m)),
                ]
            ),
            WonDate
        );
        twentyFour.IsValid.ShouldBeTrue();
        twentyFour.Lines.Count.ShouldBe(24);
        Manual(100m).Issues.ShouldBe([new AllocationIssue(AllocationError.LineCountOutOfRange)]);
        var twentyFive = Allocation.Plan(
            25m,
            new AllocationInput(
                AllocationTemplate.Manual,
                null,
                null,
                [
                    .. Enumerable
                        .Range(0, 25)
                        .Select(i => new ManualLineInput(WinMonth.AddMonths(i % 24), 1m)),
                ]
            ),
            WonDate
        );
        twentyFive.IsValid.ShouldBeFalse();
        twentyFive.Errors.ShouldContain(AllocationError.LineCountOutOfRange);

        // Dönem: kazanma ayı ve +23 kabul; −1 ve +24 red.
        Manual(100m, (WinMonth.AddMonths(23), 100m)).IsValid.ShouldBeTrue();
        Manual(100m, (WinMonth.AddMonths(-1), 100m))
            .Issues.ShouldBe([new AllocationIssue(AllocationError.LinePeriodBeforeWinMonth, 0)]);
        Manual(100m, (WinMonth, 50m), (WinMonth.AddMonths(24), 50m))
            .Issues.ShouldBe([new AllocationIssue(AllocationError.LinePeriodTooFarAhead, 1)]);

        // Aynı dönem: tekrarlanan her satırda.
        Manual(100m, (WinMonth, 50m), (WinMonth.AddMonths(1), 25m), (WinMonth, 25m))
            .Issues.ShouldBe([
                new AllocationIssue(AllocationError.DuplicatePeriod, 0),
                new AllocationIssue(AllocationError.DuplicatePeriod, 2),
            ]);

        // Boş dönem.
        Manual(100m, (null, 100m))
            .Issues.ShouldBe([new AllocationIssue(AllocationError.LinePeriodMissing, 0)]);

        // Tutar: 0,01 kabul; boş, 0,00, eksi red ve toplamda 0 sayılır; 3 ondalık red.
        Manual(100.01m, (WinMonth, 100m), (WinMonth.AddMonths(1), 0.01m)).IsValid.ShouldBeTrue();
        foreach (var amount in new decimal?[] { null, 0.00m, -5m })
        {
            var plan = Manual(100m, (WinMonth, 100m), (WinMonth.AddMonths(1), amount));
            plan.Issues.ShouldBe([new AllocationIssue(AllocationError.LineAmountBelowMinimum, 1)]);
            plan.EnteredTotal.ShouldBe(100m);
            plan.EnteredLines.ShouldBe([new AllocationLine(WinMonth, 100m)]);
        }

        var scale = Manual(100m, (WinMonth, 99.995m), (WinMonth.AddMonths(1), 0.005m));
        scale.Issues.ShouldBe([
            new AllocationIssue(AllocationError.LineAmountScale, 0),
            new AllocationIssue(AllocationError.LineAmountScale, 1),
            new AllocationIssue(AllocationError.TotalMismatch),
        ]);
        scale.EnteredTotal.ShouldBe(0m);
        scale.EnteredLines.ShouldBeEmpty();
    }

    private static decimal Signed(string invariant) =>
        decimal.Parse(
            invariant,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture
        );

    // Review round 1 L-2: sınırın belirgin üstünde (101 satır) satırlar tek tek doğrulanmaz, yalnız sayı hatası;
    // 100 satırda satır hataları hâlâ raporlanır.
    [Fact]
    public void Manual_FarTooManyLines_OnlyCountError()
    {
        var hundredOne = Manual(
            100m,
            [.. Enumerable.Range(0, 101).Select(_ => ((Period?)null, (decimal?)null))]
        );
        hundredOne.Issues.ShouldBe([new AllocationIssue(AllocationError.LineCountOutOfRange)]);
        hundredOne.Lines.ShouldBeEmpty();

        var hundred = Manual(
            100m,
            [.. Enumerable.Range(0, 100).Select(_ => ((Period?)null, (decimal?)null))]
        );
        hundred.Issues.ShouldContain(new AllocationIssue(AllocationError.LinePeriodMissing, 99));
    }

    private static AllocationPlan Manual(
        decimal contractAmount,
        params (Period? Period, decimal? Amount)[] lines
    ) =>
        Allocation.Plan(
            contractAmount,
            new AllocationInput(
                AllocationTemplate.Manual,
                null,
                null,
                [.. lines.Select(l => new ManualLineInput(l.Period, l.Amount))]
            ),
            WonDate
        );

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
