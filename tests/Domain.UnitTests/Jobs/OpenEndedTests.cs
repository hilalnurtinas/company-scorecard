using System.Reflection;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Jobs;

namespace CompanyScorecard.Domain.UnitTests.Jobs;

/// <summary>
/// Spec 0033 — AC-2 (ilk plan: başlangıçtan max(başlangıç + 11, bu ay + 11)'e kadar ardışık, her satır tam aylık
/// bedel; geçen ay başlayan işte 13 satır), AC-3 (kayan ufuk: eksik aylar birlikte eklenir, aynı ayda tekrar
/// eklenmez), AC-4 (Σ satır = sözleşme her adımda; kısmi tahsilatla bölünmüş dönem yeniden eklenmez) ve AC-5
/// (kapalı işin planı uzamaz). Plan R1: para <c>decimal</c>, yuvarlama yok.
/// </summary>
public sealed class OpenEndedTests
{
    private const decimal Monthly = 45_000.00m;
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 15);
    private static readonly Period December = new(2026, 12);

    [Fact]
    public void OpenEnded_InitialPlan_TwelveLines()
    {
        var plan = Plan(Monthly, December, Today, December);

        plan.IsValid.ShouldBeTrue();
        plan.Lines.ShouldBe(
            Enumerable.Range(0, 12).Select(i => new AllocationLine(December.AddMonths(i), Monthly))
        );
        plan.Lines[^1].Period.ShouldBe(new Period(2027, 11));
        plan.ContractAmount.ShouldBe(540_000.00m);
        plan.Total.ShouldBe(plan.ContractAmount);

        // Başlangıç 12 ay ileri: 12 satır başlangıçtan (başlangıç + 11 bu ay + 11'den büyük).
        var ahead = Plan(Monthly, December.AddMonths(12), Today, December);
        ahead.IsValid.ShouldBeTrue();
        ahead
            .Lines.Select(l => l.Period)
            .ShouldBe(Enumerable.Range(12, 12).Select(December.AddMonths));
        ahead.ContractAmount.ShouldBe(540_000.00m);

        // Ay sayısı dikkate alınmaz; kuruşlu bedel kuruş farkı üretmez.
        var cents = Allocation.Plan(
            1_234.57m,
            new AllocationInput(AllocationTemplate.RecurringOpenEnded, 3, December, null, December),
            Today
        );
        cents.Lines.Count.ShouldBe(12);
        cents.Lines.ShouldAllBe(l => l.Amount == 1_234.57m);
        cents.ContractAmount.ShouldBe(14_814.84m);

        // Başlangıç kuralları 0032 aylık tekrarlıdaki gibi; kurumun bu ayı olmadan süresiz plan üretilmez.
        Plan(Monthly, December.AddMonths(-1), Today, December)
            .Errors.ShouldBe([AllocationError.StartBeforeWinMonth]);
        Plan(Monthly, December.AddMonths(13), Today, December)
            .Errors.ShouldBe([AllocationError.StartTooFarAhead]);
        Should.Throw<ArgumentException>(() =>
            Allocation.Plan(
                Monthly,
                new AllocationInput(AllocationTemplate.RecurringOpenEnded, null, December),
                Today
            )
        );

        // İş: aylık bedel saklanır, taksit sayısı ilk plandaki satır sayısıdır.
        var job = NewJob(December, Today, December);
        job.MonthlyAmount.ShouldBe(Monthly);
        job.Installments.ShouldBe(12);
        job.ContractAmount.ShouldBe(540_000.00m);
        job.StartPeriod.ShouldBe(December);
        job.Lines.ShouldAllBe(l => l.Status == RevenueLineStatus.Pending);

        // Diğer şablonlarda aylık bedel yok.
        var recurring = Job.OpenFromQuote(
            Guid.CreateVersion7(),
            new JobNumber(2),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Monthly,
            Today,
            new AllocationInput(AllocationTemplate.Recurring, 12, December),
            Now
        );
        recurring.MonthlyAmount.ShouldBeNull();
    }

    [Fact]
    public void OpenEnded_InitialPlan_PastStart_ThirteenLines()
    {
        // Geçen ay tarihli kazanma ve geçen ay başlangıç: geçen ay … bu ay + 11 (13 satır).
        var wonLastMonth = new DateOnly(2026, 11, 20);
        var november = new Period(2026, 11);

        var plan = Plan(Monthly, november, wonLastMonth, December);

        plan.IsValid.ShouldBeTrue();
        plan.Lines.Count.ShouldBe(13);
        plan.Lines[0].Period.ShouldBe(november);
        plan.Lines[^1].Period.ShouldBe(new Period(2027, 11));
        plan.Lines.ShouldAllBe(l => l.Amount == Monthly);
        plan.ContractAmount.ShouldBe(585_000.00m);

        var job = NewJob(november, wonLastMonth, December);
        job.Installments.ShouldBe(13);
        job.ContractAmount.ShouldBe(585_000.00m);
        job.Lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);

        // Geçen ay kazanılıp bu ay başlayan: 12 satır.
        Plan(Monthly, December, wonLastMonth, December).Lines.Count.ShouldBe(12);
    }

    [Fact]
    public void ExtendOpenEnded_AddsMissingMonths()
    {
        var job = NewJob(December, Today, December);

        // Aynı ayda uzatma bir şey eklemez.
        job.ExtendOpenEnded(December, Now).ShouldBeEmpty();
        job.Lines.Count.ShouldBe(12);
        job.ContractAmount.ShouldBe(540_000.00m);

        // 2027-02: iki ay birlikte eklenir (2027-12, 2028-01); 14 satır, ₺630.000,00.
        var added = job.ExtendOpenEnded(new Period(2027, 2), Now.AddMonths(2));

        added.Select(l => l.Period).ShouldBe([new Period(2027, 12), new Period(2028, 1)]);
        added.ShouldAllBe(l =>
            l.Amount == Monthly && l.Status == RevenueLineStatus.Pending && l.JobId == job.Id
        );
        added.ShouldAllBe(l => l.OrganizationId == job.OrganizationId);
        job.Lines.Count.ShouldBe(14);
        job.Lines.Select(l => l.Period)
            .ShouldBe(Enumerable.Range(0, 14).Select(December.AddMonths));
        job.ContractAmount.ShouldBe(630_000.00m);
        job.Installments.ShouldBe(12);
        job.MonthlyAmount.ShouldBe(Monthly);

        // Aynı ayda tekrar: değişiklik yok; geriye dönük ay hiçbir şey eklemez.
        job.ExtendOpenEnded(new Period(2027, 2), Now.AddMonths(2)).ShouldBeEmpty();
        job.ExtendOpenEnded(December, Now.AddMonths(2)).ShouldBeEmpty();
        job.Lines.Count.ShouldBe(14);
        job.ContractAmount.ShouldBe(630_000.00m);
    }

    [Fact]
    public void ExtendOpenEnded_SumEqualsContract()
    {
        var job = NewJob(December, Today, December);

        // Her ay adım adım ve birkaç ay atlanarak: her adımdan sonra Σ satır = sözleşme.
        foreach (var month in new[] { 1, 2, 3, 7, 8, 20, 21 })
        {
            job.ExtendOpenEnded(December.AddMonths(month), Now);

            job.Lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);
            job.ContractAmount.ShouldBe(Monthly * job.Lines.Count);
            job.Lines.Max(l => l.Period).ShouldBe(December.AddMonths(month + 11));
            job.Lines.Select(l => l.Period).Distinct().Count().ShouldBe(job.Lines.Count);
        }

        // Bozulmuş değişmezle (satır toplamı ≠ sözleşme) uzatılmaz ve hiçbir şey değişmez.
        var broken = NewJob(December, Today, December);
        typeof(Job)
            .GetProperty(nameof(Job.ContractAmount), BindingFlags.Public | BindingFlags.Instance)!
            .SetValue(broken, 1m);
        Should.Throw<InvalidOperationException>(() =>
            broken.ExtendOpenEnded(December.AddMonths(2), Now)
        );
        broken.Lines.Count.ShouldBe(12);
        broken.ContractAmount.ShouldBe(1m);

        // Süresiz olmayan iş uzatılmaz.
        var recurring = Job.OpenFromQuote(
            Guid.CreateVersion7(),
            new JobNumber(3),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Monthly,
            Today,
            new AllocationInput(AllocationTemplate.Recurring, 12, December),
            Now
        );
        Should.Throw<InvalidOperationException>(() =>
            recurring.ExtendOpenEnded(December.AddMonths(2), Now)
        );
        recurring.Lines.Count.ShouldBe(12);
    }

    [Fact]
    public void ExtendOpenEnded_SplitPeriod_NotReadded()
    {
        var job = NewJob(December, Today, December);
        var user = Guid.CreateVersion7();

        // Son dönemin (2027-11) satırı kısmen tahsil edilir: aynı dönemde iki satır (BR-8).
        var last = job.Lines[^1];
        var remainder = last.Collect(20_000.00m, Today, null, user, Now, Today, Today);
        remainder.ShouldNotBeNull();
        AddLoadedLine(job, remainder);
        job.Lines.Count(l => l.Period == new Period(2027, 11)).ShouldBe(2);
        job.Lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);

        // Aynı ay: bölünmüş dönem tek dönem sayılır, eklenmez.
        job.ExtendOpenEnded(December, Now).ShouldBeEmpty();

        // Bir ay sonra yalnız 2027-12 eklenir; 2027-11 yeniden eklenmez.
        var added = job.ExtendOpenEnded(December.AddMonths(1), Now);

        added.Select(l => l.Period).ShouldBe([new Period(2027, 12)]);
        job.Lines.Count(l => l.Period == new Period(2027, 11)).ShouldBe(2);
        job.Lines.Count.ShouldBe(14);
        job.ContractAmount.ShouldBe(585_000.00m);
        job.Lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);
    }

    [Fact]
    public void ExtendOpenEnded_ClosedJob_Throws()
    {
        var user = Guid.CreateVersion7();
        var cancelled = NewJob(December, Today, December);
        cancelled.Cancel("Müşteri sözleşmeyi feshetti.", user, Today, Now);

        Should.Throw<InvalidOperationException>(() =>
            cancelled.ExtendOpenEnded(December.AddMonths(2), Now)
        );

        cancelled.Lines.Count.ShouldBe(12);
        cancelled.ContractAmount.ShouldBe(540_000.00m);
        cancelled.Status.ShouldBe(JobStatus.Cancelled);

        // AKTİF süresiz iş tamamlanamaz: gelecek aylar hep BEKLİYOR (0031 kuralı, spec 0033 Req 6).
        var active = NewJob(December, Today, December);
        Should.Throw<InvalidOperationException>(() =>
            active.Complete(active.Lines, user, Today, Now)
        );
        active.Status.ShouldBe(JobStatus.Active);
    }

    // Spec 0033 Req 6 (plan A-3): süresiz iş, satırlarının hepsi peşin tahsil edilmiş olsa bile tamamlanamaz.
    [Fact]
    public void Complete_OpenEnded_Throws()
    {
        var user = Guid.CreateVersion7();
        var job = NewJob(December, Today, December);
        foreach (var line in job.Lines)
        {
            line.Collect(line.Amount, Today, null, user, Now, Today, Today);
        }

        job.Lines.ShouldAllBe(l => l.Status == RevenueLineStatus.Collected);
        Should.Throw<InvalidOperationException>(() => job.Complete(job.Lines, user, Today, Now));
        job.Status.ShouldBe(JobStatus.Active);
    }

    private static AllocationPlan Plan(
        decimal amount,
        Period start,
        DateOnly wonDate,
        Period currentMonth
    ) =>
        Allocation.Plan(
            amount,
            new AllocationInput(
                AllocationTemplate.RecurringOpenEnded,
                null,
                start,
                null,
                currentMonth
            ),
            wonDate
        );

    private static Job NewJob(Period start, DateOnly wonDate, Period currentMonth) =>
        Job.OpenFromQuote(
            Guid.CreateVersion7(),
            new JobNumber(1),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Monthly,
            wonDate,
            new AllocationInput(
                AllocationTemplate.RecurringOpenEnded,
                null,
                start,
                null,
                currentMonth
            ),
            Now
        );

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
