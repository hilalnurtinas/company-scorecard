using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.UnitTests.Jobs;

namespace CompanyScorecard.Domain.UnitTests.EventLog;

/// <summary>
/// Spec 0012 — AC-9 (Req 12, plan R4): "Tahsil edildi" olayı iş no, dönem, tahsil edilen tutar, tahsilat
/// tarihi, tam/kısmi ve geçmiş ay işaretiyle; kısmide tek "Satır bölündü" olayı (varlık eski satır, ilgili
/// varlık yeni satır, kalan tutar). Satır olaylarında teklif durumu yoktur.
/// </summary>
public sealed class RevenueLineEventLogEntryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 9);
    private static readonly DateOnly WonDate = new(2026, 11, 5);

    [Fact]
    public void LineCollected_Full_DetailsWithoutRemainder()
    {
        var line = RevenueLineCollectTests.NewJob(300m, 3).Lines[1];
        var userId = Guid.CreateVersion7();
        line.Collect(line.Amount, Today, "Not metni", userId, Now, Today, WonDate).ShouldBeNull();

        var entry = EventLogEntry.LineCollected(line, "İŞ-001", null, Today, userId, Now);

        entry.Id.Version.ShouldBe(7);
        entry.OrganizationId.ShouldBe(line.OrganizationId);
        entry.EntityType.ShouldBe("revenue_line");
        entry.EntityId.ShouldBe(line.Id);
        entry.Type.ShouldBe(EventLogType.Collected);
        entry.FromStatus.ShouldBeNull();
        entry.ToStatus.ShouldBeNull();
        entry.JobNumber.ShouldBe("İŞ-001");
        entry.Period.ShouldBe(new Period(2026, 12));
        entry.Amount.ShouldBe(100m);
        entry.RemainingAmount.ShouldBeNull();
        entry.Date.ShouldBe(Today);
        entry.PastMonthCorrection.ShouldBe(false);
        entry.RelatedEntityId.ShouldBeNull();
        entry.UserId.ShouldBe(userId);
        entry.OccurredAt.ShouldBe(Now);
        typeof(EventLogEntry)
            .GetProperties()
            .Where(p => p.PropertyType == typeof(string))
            .Select(p => (string?)p.GetValue(entry))
            .ShouldAllBe(v => v == null || !v.Contains("Not metni"));
    }

    [Fact]
    public void LineCollected_PartialPastMonth_RemainderAndCorrectionFlag()
    {
        var line = RevenueLineCollectTests.NewJob(1_250_000.50m, 3).Lines[0];
        var userId = Guid.CreateVersion7();
        var date = new DateOnly(2026, 11, 28);
        var remainder = line.Collect(250_000m, date, null, userId, Now, Today, WonDate);

        var collected = EventLogEntry.LineCollected(line, "İŞ-007", remainder, Today, userId, Now);
        var split = EventLogEntry.LineSplit(line, remainder!, "İŞ-007", userId, Now);

        collected.Amount.ShouldBe(250_000m);
        collected.RemainingAmount.ShouldBe(166_666.83m);
        collected.Date.ShouldBe(date);
        collected.PastMonthCorrection.ShouldBe(true);
        collected.Period.ShouldBe(new Period(2026, 11));

        split.Type.ShouldBe(EventLogType.LineSplit);
        split.EntityType.ShouldBe("revenue_line");
        split.EntityId.ShouldBe(line.Id);
        split.RelatedEntityId.ShouldBe(remainder!.Id);
        split.Amount.ShouldBe(250_000m);
        split.RemainingAmount.ShouldBe(166_666.83m);
        split.Period.ShouldBe(new Period(2026, 11));
        split.JobNumber.ShouldBe("İŞ-007");
        split.ToStatus.ShouldBeNull();
        split.Date.ShouldBeNull();
        split.PastMonthCorrection.ShouldBeNull();
        split.UserId.ShouldBe(userId);
    }

    [Fact]
    public void LineEvents_NotCollectedOrForeignRemainder_Throws()
    {
        var job = RevenueLineCollectTests.NewJob(300m, 3);
        var pending = job.Lines[0];
        var userId = Guid.CreateVersion7();
        Should.Throw<InvalidOperationException>(() =>
            EventLogEntry.LineCollected(pending, "İŞ-001", null, Today, userId, Now)
        );

        var line = job.Lines[1];
        var remainder = line.Collect(40m, Today, null, userId, Now, Today, WonDate)!;
        Should.Throw<InvalidOperationException>(() =>
            EventLogEntry.LineSplit(line, pending, "İŞ-001", userId, Now)
        );
        Should.Throw<ArgumentException>(() =>
            EventLogEntry.LineCollected(line, "İŞ-001", pending, Today, userId, Now)
        );
        Should.Throw<ArgumentException>(() =>
            EventLogEntry.LineSplit(line, remainder, " ", userId, Now)
        );
        Should.Throw<ArgumentException>(() =>
            EventLogEntry.LineCollected(line, "İŞ-001", remainder, Today, Guid.Empty, Now)
        );
    }
}
