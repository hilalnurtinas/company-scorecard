using CompanyScorecard.Domain.Jobs;

namespace CompanyScorecard.Domain.UnitTests.Jobs;

/// <summary>
/// Spec 0031 — AC-1 (tamamlama yalnız tüm satırlar TAHSİL EDİLDİ iken), AC-2 (tahsil bekleyen satırla
/// tamamlanmaz), AC-3 (iptal gerekçe ve kapanış bilgisi yazar; satırlar değişmez), AC-5 (gerekçe sınırları),
/// AC-6 (kapalı işte ikinci geçiş yok).
/// </summary>
public sealed class JobTransitionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 14);
    private static readonly DateOnly WonDate = new(2026, 11, 5);

    [Fact]
    public void Complete_AllCollected_BecomesCompleted()
    {
        var job = RevenueLineCollectTests.NewJob(300m, 3);
        CollectAll(job);
        var userId = Guid.CreateVersion7();
        var before = Snapshot(job);

        job.Complete(job.Lines, userId, Today, Now);

        job.Status.ShouldBe(JobStatus.Completed);
        job.ClosedOn.ShouldBe(Today);
        job.ClosedAt.ShouldBe(Now);
        job.ClosedBy.ShouldBe(userId);
        job.CancelReason.ShouldBeNull();
        Snapshot(job).ShouldBe(before);
        job.Lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);
    }

    [Fact]
    public void Complete_WithOpenLine_Throws()
    {
        var job = RevenueLineCollectTests.NewJob(300m, 3);
        var user = Guid.CreateVersion7();
        job.Lines[0].Collect(100m, Today, null, user, Now, Today, WonDate);
        job.Lines[2].Collect(40m, Today, null, user, Now, Today, WonDate);

        Should.Throw<InvalidOperationException>(() => job.Complete(job.Lines, user, Today, Now));

        job.Status.ShouldBe(JobStatus.Active);
        job.ClosedOn.ShouldBeNull();
        job.ClosedAt.ShouldBeNull();
        job.ClosedBy.ShouldBeNull();

        // Başka işin satırları ya da boş satır listesiyle de tamamlanmaz.
        var other = RevenueLineCollectTests.NewJob(100m, 1);
        CollectAll(other);
        Should.Throw<ArgumentException>(() => job.Complete(other.Lines, user, Today, Now));
        Should.Throw<ArgumentException>(() => job.Complete([], user, Today, Now));
        job.Status.ShouldBe(JobStatus.Active);
    }

    [Fact]
    public void Cancel_SetsReasonAndClosure()
    {
        var job = RevenueLineCollectTests.NewJob(300m, 3);
        var user = Guid.CreateVersion7();
        job.Lines[0].Collect(100m, Today, null, user, Now, Today, WonDate);
        var before = Snapshot(job);

        job.Cancel("  Müşteri sözleşmeyi feshetti.  ", user, Today, Now);

        job.Status.ShouldBe(JobStatus.Cancelled);
        job.CancelReason.ShouldBe("Müşteri sözleşmeyi feshetti.");
        job.ClosedOn.ShouldBe(Today);
        job.ClosedAt.ShouldBe(Now);
        job.ClosedBy.ShouldBe(user);

        // Satırlar silinmez ve değişmez: tutar, dönem, saklanan durum; Σ = sözleşme.
        Snapshot(job).ShouldBe(before);
        job.Lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);
    }

    [Fact]
    public void Transition_ClosedJob_Throws()
    {
        var user = Guid.CreateVersion7();
        var completed = RevenueLineCollectTests.NewJob(100m, 1);
        CollectAll(completed);
        completed.Complete(completed.Lines, user, Today, Now);
        var cancelled = RevenueLineCollectTests.NewJob(100m, 1);
        cancelled.Cancel("Gerekçe", user, Today, Now);

        foreach (var job in new[] { completed, cancelled })
        {
            var status = job.Status;
            var reason = job.CancelReason;
            var later = Now.AddDays(1);
            Should.Throw<InvalidOperationException>(() =>
                job.Complete(job.Lines, Guid.CreateVersion7(), Today.AddDays(1), later)
            );
            Should.Throw<InvalidOperationException>(() =>
                job.Cancel("Yeni gerekçe", Guid.CreateVersion7(), Today.AddDays(1), later)
            );
            job.Status.ShouldBe(status);
            job.CancelReason.ShouldBe(reason);
            job.ClosedAt.ShouldBe(Now);
            job.ClosedBy.ShouldBe(user);
        }

        // Boş kullanıcıyla geçiş yok.
        var active = RevenueLineCollectTests.NewJob(100m, 1);
        Should.Throw<ArgumentException>(() => active.Cancel("Gerekçe", Guid.Empty, Today, Now));
        active.Status.ShouldBe(JobStatus.Active);
    }

    [Theory]
    [InlineData(null, CancelReasonError.Missing)]
    [InlineData("", CancelReasonError.Missing)]
    [InlineData("   ", CancelReasonError.Missing)]
    [InlineData("\t\n ", CancelReasonError.Missing)]
    [InlineData("501", CancelReasonError.TooLong)]
    [InlineData("500", null)]
    [InlineData("500-padded", null)]
    [InlineData("x", null)]
    public void CheckReason_Bounds(string? reason, CancelReasonError? expected)
    {
        var text = reason switch
        {
            "501" => new string('g', 501),
            "500" => new string('g', 500),
            "500-padded" => "  " + new string('g', 500) + "  ",
            _ => reason,
        };

        Job.CheckReason(text).ShouldBe(expected);
        var job = RevenueLineCollectTests.NewJob(100m, 1);
        if (expected is null)
        {
            job.Cancel(text, Guid.CreateVersion7(), Today, Now);
            job.CancelReason.ShouldBe(text!.Trim());
        }
        else
        {
            Should.Throw<ArgumentException>(() =>
                job.Cancel(text, Guid.CreateVersion7(), Today, Now)
            );
            job.Status.ShouldBe(JobStatus.Active);
            job.CancelReason.ShouldBeNull();
        }
    }

    private static void CollectAll(Job job)
    {
        foreach (var line in job.Lines)
        {
            line.Collect(line.Amount, Today, null, Guid.CreateVersion7(), Now, Today, WonDate);
        }
    }

    private static string Snapshot(Job job) =>
        string.Join(
            '\n',
            job.Lines.Select(l =>
                string.Join('|', l.Id, l.Period, l.Amount, l.Status, l.CollectedDate, l.CollectedBy)
            )
        );
}
