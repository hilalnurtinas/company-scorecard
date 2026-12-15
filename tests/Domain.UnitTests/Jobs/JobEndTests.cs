using System.Reflection;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Jobs;

namespace CompanyScorecard.Domain.UnitTests.Jobs;

/// <summary>
/// Spec 0034 — AC-2 (son ay sınırları: en erken başlangıç ile tahsilat geçmişi olan son satırın büyüğü, en geç bu ay
/// + 11; geçmiş ay kabul), AC-4 (son aydan sonraki satırlar silinir, sözleşme aynı adımda düşer, Σ satır = sözleşme;
/// son ay son satırın dönemiyse satır silinmez) ve AC-5 (sonlandırılmış işin planı uzamaz; 0031 kuralıyla
/// tamamlanır). Para <c>decimal</c>, yuvarlama yok (plan R1).
/// </summary>
public sealed class JobEndTests
{
    private const decimal Monthly = 45_000.00m;
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 14);
    private static readonly DateOnly WonDate = new(2026, 10, 1);
    private static readonly Period October = new(2026, 10);
    private static readonly Period November = new(2026, 11);
    private static readonly Period December = new(2026, 12);
    private static readonly Guid User = Guid.CreateVersion7();

    [Fact]
    public void EndOpenEnded_Bounds()
    {
        // Tahsilatsız iş: en erken başlangıç dönemi (Ekim 2026), en geç bu ay + 11 (Kasım 2027).
        var job = OctoberJob();
        var bounds = job.EndBounds(null, December);
        bounds.ShouldBe(new EndPeriodBounds(October, new Period(2027, 11), false));
        Job.CheckEndPeriod(October, bounds).ShouldBeNull();
        Job.CheckEndPeriod(new Period(2027, 11), bounds).ShouldBeNull();
        Job.CheckEndPeriod(new Period(2026, 9), bounds).ShouldBe(EndPeriodError.BeforeStart);
        Job.CheckEndPeriod(new Period(2027, 12), bounds).ShouldBe(EndPeriodError.AfterLatest);

        // Tahsil edilmiş son satır (Kasım 2026) en erken sınırdır; bir ay öncesi reddedilir.
        Collect(job, October);
        Collect(job, November);
        bounds = job.EndBounds(null, December);
        bounds.ShouldBe(new EndPeriodBounds(November, new Period(2027, 11), true));
        Job.CheckEndPeriod(November, bounds).ShouldBeNull();
        Job.CheckEndPeriod(October, bounds).ShouldBe(EndPeriodError.BeforeCollected);

        // Tahsilatı geri alınmış satırın dönemi de en erken sınırdır (satır BEKLİYOR görünse de).
        var reversed = OctoberJob();
        var line = Collect(reversed, new Period(2027, 1));
        line.ReverseCollection("Banka iadesi", User, Now);
        line.Status.ShouldBe(RevenueLineStatus.Pending);
        reversed.EndBounds(null, December).Earliest.ShouldBe(October);
        reversed
            .EndBounds(new Period(2027, 1), December)
            .ShouldBe(new EndPeriodBounds(new Period(2027, 1), new Period(2027, 11), true));

        // Domain son savunması: aralık dışı son ay, başlangıçtan ya da tahsil edilmiş satırdan önceki en erken sınır,
        // sonlandırılamaz iş — hiçbir şey değişmez.
        Should.Throw<ArgumentOutOfRangeException>(() =>
            job.EndOpenEnded(October, November, new Period(2027, 11), User, Today)
        );
        Should.Throw<ArgumentOutOfRangeException>(() =>
            job.EndOpenEnded(new Period(2027, 12), November, new Period(2027, 11), User, Today)
        );
        Should.Throw<ArgumentException>(() =>
            job.EndOpenEnded(November, October, new Period(2027, 11), User, Today)
        );
        Should.Throw<ArgumentException>(() =>
            OctoberJob()
                .EndOpenEnded(October, new Period(2026, 9), new Period(2027, 11), User, Today)
        );
        Should.Throw<ArgumentException>(() =>
            job.EndOpenEnded(November, November, new Period(2027, 11), Guid.Empty, Today)
        );
        job.Lines.Count.ShouldBe(14);
        job.ContractAmount.ShouldBe(630_000.00m);
        job.EndedPeriod.ShouldBeNull();

        // Süresiz olmayan, kapalı ya da zaten sonlandırılmış iş sonlandırılamaz.
        var recurring = Job.OpenFromQuote(
            Guid.CreateVersion7(),
            new JobNumber(2),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Monthly,
            WonDate,
            new AllocationInput(AllocationTemplate.Recurring, 12, October),
            Now
        );
        recurring.CanEnd.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() =>
            recurring.EndOpenEnded(October, October, new Period(2027, 11), User, Today)
        );
        var cancelled = OctoberJob();
        cancelled.Cancel("Fesih", User, Today, Now);
        cancelled.CanEnd.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() =>
            cancelled.EndOpenEnded(October, October, new Period(2027, 11), User, Today)
        );
        var ended = OctoberJob();
        ended.CanEnd.ShouldBeTrue();
        ended.EndOpenEnded(new Period(2027, 3), October, new Period(2027, 11), User, Today);
        ended.CanEnd.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() =>
            ended.EndOpenEnded(new Period(2027, 2), October, new Period(2027, 11), User, Today)
        );
        ended.EndedPeriod.ShouldBe(new Period(2027, 3));
    }

    [Fact]
    public void EndOpenEnded_RemovesLaterLines_SumEqualsContract()
    {
        // Ekim 2026 başlangıçlı, 14 satır (₺630.000,00), iki satır tahsil edilmiş; son ay Mart 2027.
        var job = OctoberJob();
        var collected = new[] { Collect(job, October), Collect(job, November) };
        var kept = job.Lines.Where(l => l.Period <= new Period(2027, 3)).ToList();
        var bounds = job.EndBounds(null, December);

        var removed = job.EndOpenEnded(
            new Period(2027, 3),
            bounds.Earliest,
            bounds.Latest,
            User,
            Today
        );

        removed
            .Select(l => l.Period)
            .ShouldBe(Enumerable.Range(0, 8).Select(i => new Period(2027, 4).AddMonths(i)));
        removed.Sum(l => l.Amount).ShouldBe(360_000.00m);
        job.Lines.Count.ShouldBe(6);
        job.Lines.ShouldBe(kept);
        job.Lines.Select(l => l.Period).ShouldBe(Enumerable.Range(0, 6).Select(October.AddMonths));
        job.ContractAmount.ShouldBe(270_000.00m);
        job.Lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);
        collected.ShouldAllBe(l => l.Status == RevenueLineStatus.Collected && l.Amount == Monthly);
        job.EndedPeriod.ShouldBe(new Period(2027, 3));
        job.EndedOn.ShouldBe(Today);
        job.EndedBy.ShouldBe(User);
        job.Status.ShouldBe(JobStatus.Active);
        job.MonthlyAmount.ShouldBe(Monthly);

        // Geçmiş ay: son ay Kasım 2026 → sonraki (GECİKTİ dahil) tahsil edilmemiş satırlar da silinir.
        var past = OctoberJob();
        Collect(past, October);
        var pastRemoved = past.EndOpenEnded(October, October, new Period(2027, 11), User, Today);
        pastRemoved.Count.ShouldBe(13);
        past.Lines.Select(l => l.Period).ShouldBe([October]);
        past.ContractAmount.ShouldBe(Monthly);

        // Kısmi tahsilatla bölünmüş dönem tek dönemdir: kalan satır son ayın içindeyse kalır (BR-8).
        var split = OctoberJob();
        var remainder = split.Lines[2].Collect(20_000.00m, Today, null, User, Now, Today, WonDate);
        AddLoadedLine(split, remainder!);
        var splitBounds = split.EndBounds(null, December);
        splitBounds.Earliest.ShouldBe(December);
        split.EndOpenEnded(December, December, splitBounds.Latest, User, Today);
        split.Lines.Count.ShouldBe(4);
        split.ContractAmount.ShouldBe(135_000.00m);
        split.Lines.Sum(l => l.Amount).ShouldBe(split.ContractAmount);

        // Son aydan sonra tahsil edilmiş satır programlama hatasıdır (en erken sınır onu korur): hiçbir şey değişmez.
        var prepaid = OctoberJob();
        Collect(prepaid, new Period(2027, 6));
        Should.Throw<ArgumentException>(() =>
            prepaid.EndOpenEnded(new Period(2027, 3), October, new Period(2027, 11), User, Today)
        );
        prepaid.Lines.Count.ShouldBe(14);
        prepaid.ContractAmount.ShouldBe(630_000.00m);

        // Bozulmuş değişmezle (Σ satır ≠ sözleşme) sonlandırılmaz.
        var broken = OctoberJob();
        typeof(Job)
            .GetProperty(nameof(Job.ContractAmount), BindingFlags.Public | BindingFlags.Instance)!
            .SetValue(broken, 1m);
        Should.Throw<InvalidOperationException>(() =>
            broken.EndOpenEnded(new Period(2027, 3), October, new Period(2027, 11), User, Today)
        );
        broken.Lines.Count.ShouldBe(14);
        broken.EndedPeriod.ShouldBeNull();
    }

    [Fact]
    public void EndOpenEnded_LastLine_NoRemoval()
    {
        var job = OctoberJob();
        var last = job.Lines.Max(l => l.Period);
        last.ShouldBe(new Period(2027, 11));

        var removed = job.EndOpenEnded(last, October, new Period(2027, 11), User, Today);

        removed.ShouldBeEmpty();
        job.Lines.Count.ShouldBe(14);
        job.ContractAmount.ShouldBe(630_000.00m);
        job.Lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);
        job.EndedPeriod.ShouldBe(last);
        job.EndedOn.ShouldBe(Today);
        job.EndedBy.ShouldBe(User);
        job.CanEnd.ShouldBeFalse();
    }

    [Fact]
    public void ExtendOpenEnded_Ended_NoExtension()
    {
        var job = OctoberJob();
        job.EndOpenEnded(new Period(2027, 3), October, new Period(2027, 11), User, Today);

        // Sonraki aylarda plan uzamaz (BR-14): hiçbir şey eklenmez, sözleşme değişmez.
        foreach (var month in new[] { 1, 2, 6, 24 })
        {
            job.ExtendOpenEnded(December.AddMonths(month), Now.AddMonths(month)).ShouldBeEmpty();
        }

        job.Lines.Count.ShouldBe(6);
        job.ContractAmount.ShouldBe(270_000.00m);
        job.Lines.Max(l => l.Period).ShouldBe(new Period(2027, 3));

        // Sonlandırılmış iş 0031 kuralıyla tamamlanır: tahsil bekleyen satır varken reddedilir, hepsi tahsil edilince
        // TAMAMLANDI olur.
        Should.Throw<InvalidOperationException>(() => job.Complete(job.Lines, User, Today, Now));
        job.Status.ShouldBe(JobStatus.Active);
        foreach (var line in job.Lines)
        {
            line.Collect(line.Amount, Today, null, User, Now, Today, WonDate);
        }

        job.Complete(job.Lines, User, Today, Now);
        job.Status.ShouldBe(JobStatus.Completed);

        // Sonlandırılmamış süresiz iş yine tamamlanamaz (spec 0033 Req 6).
        var open = OctoberJob();
        foreach (var line in open.Lines)
        {
            line.Collect(line.Amount, Today, null, User, Now, Today, WonDate);
        }

        Should.Throw<InvalidOperationException>(() => open.Complete(open.Lines, User, Today, Now));
        open.Status.ShouldBe(JobStatus.Active);
    }

    /// <summary>Ekim 2026'da kazanılıp Ekim'de başlayan, bu ay Aralık 2026 iken açılmış süresiz iş: 14 satır.</summary>
    internal static Job OctoberJob() =>
        Job.OpenFromQuote(
            Guid.CreateVersion7(),
            new JobNumber(1),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Monthly,
            WonDate,
            new AllocationInput(
                AllocationTemplate.RecurringOpenEnded,
                null,
                October,
                null,
                December
            ),
            Now
        );

    private static RevenueLine Collect(Job job, Period period)
    {
        var line = job.Lines.Single(l => l.Period == period);
        line.Collect(line.Amount, Today, null, User, Now, Today, WonDate);
        return line;
    }

    /// <summary>Kısmi tahsilatın kalan satırını işe ekler (veritabanından yüklenmiş işte olduğu gibi).</summary>
    private static void AddLoadedLine(Job job, RevenueLine line)
    {
        var lines =
            (List<RevenueLine>)
                typeof(Job)
                    .GetField("_lines", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .GetValue(job)!;
        lines.Add(line);
    }
}
