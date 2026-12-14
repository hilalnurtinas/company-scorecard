using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.UnitTests.Jobs;

namespace CompanyScorecard.Domain.UnitTests.EventLog;

/// <summary>
/// Spec 0031 — AC-1, AC-3, AC-10 (Req 11, plan R4, R6): "İş tamamlandı" / "İş iptal edildi" olayı varlık iş,
/// ilgili varlık teklif, iş no, AKTİF → yeni durum; iptalde düşen satır sayısı ve tutarı; kullanıcı ve zaman
/// işin kapanış bilgisinden; gerekçe olaya girmez. Kapanmamış iş için olay yok.
/// </summary>
public sealed class JobEventLogEntryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 14);
    private static readonly DateOnly WonDate = new(2026, 11, 5);

    [Fact]
    public void JobTransitioned_Completed_DetailsWithoutCounts()
    {
        var job = RevenueLineCollectTests.NewJob(300m, 3);
        foreach (var line in job.Lines)
        {
            line.Collect(line.Amount, Today, null, Guid.CreateVersion7(), Now, Today, WonDate);
        }

        var userId = Guid.CreateVersion7();
        job.Complete(job.Lines, userId, Today, Now);

        var entry = EventLogEntry.JobTransitioned(job, job.Lines);

        entry.Id.Version.ShouldBe(7);
        entry.OrganizationId.ShouldBe(job.OrganizationId);
        entry.EntityType.ShouldBe("job");
        entry.EntityId.ShouldBe(job.Id);
        entry.RelatedEntityId.ShouldBe(job.QuoteId);
        entry.Type.ShouldBe(EventLogType.JobCompleted);
        entry.JobNumber.ShouldBe("İŞ-001");
        entry.FromJobStatus.ShouldBe(JobStatus.Active);
        entry.ToJobStatus.ShouldBe(JobStatus.Completed);
        entry.ItemCount.ShouldBeNull();
        entry.Amount.ShouldBeNull();
        entry.FromStatus.ShouldBeNull();
        entry.ToStatus.ShouldBeNull();
        entry.UserId.ShouldBe(userId);
        entry.OccurredAt.ShouldBe(Now);
    }

    [Fact]
    public void JobTransitioned_Cancelled_OpenCountAndAmountWithoutReason()
    {
        var job = RevenueLineCollectTests.NewJob(1_250_000.50m, 3);
        var userId = Guid.CreateVersion7();
        var remainder = job.Lines[0].Collect(250_000m, Today, null, userId, Now, Today, WonDate);
        remainder.ShouldNotBeNull();
        List<RevenueLine> lines = [.. job.Lines, remainder];
        const string reason = "Gizli-iptal-gerekcesi-0031";
        job.Cancel(reason, userId, Today, Now);

        var entry = EventLogEntry.JobTransitioned(job, lines);

        entry.Type.ShouldBe(EventLogType.JobCancelled);
        entry.FromJobStatus.ShouldBe(JobStatus.Active);
        entry.ToJobStatus.ShouldBe(JobStatus.Cancelled);
        entry.ItemCount.ShouldBe(3);
        entry.Amount.ShouldBe(1_000_000.50m);
        entry.RelatedEntityId.ShouldBe(job.QuoteId);
        entry.UserId.ShouldBe(userId);
        typeof(EventLogEntry)
            .GetProperties()
            .Where(p => p.PropertyType == typeof(string))
            .Select(p => (string?)p.GetValue(entry))
            .ShouldAllBe(v => v == null || !v.Contains("Gizli"));
    }

    [Fact]
    public void JobTransitioned_ActiveJobOrForeignLines_Throws()
    {
        var job = RevenueLineCollectTests.NewJob(300m, 3);
        Should.Throw<InvalidOperationException>(() =>
            EventLogEntry.JobTransitioned(job, job.Lines)
        );

        job.Cancel("Gerekçe", Guid.CreateVersion7(), Today, Now);
        var other = RevenueLineCollectTests.NewJob(100m, 1);
        Should.Throw<ArgumentException>(() => EventLogEntry.JobTransitioned(job, other.Lines));
    }
}
