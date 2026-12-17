using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;

namespace CompanyScorecard.Domain.UnitTests.EventLog;

/// <summary>
/// Spec 0036 — AC-6 (Req 9): "İş açıldı (doğrudan sözleşme)" olayı varlık iş, ilgili varlık yok; iş no, şablon ve satır
/// sayısı (aylık tekrarlıda ay sayısı); konu, tutar, müşteri ve geçmiş ay işareti yok. Tekliften açılan işe olay yok.
/// </summary>
public sealed class DirectJobEventLogEntryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void JobOpenedDirect_Fields()
    {
        var job = Job.OpenDirect(
            Guid.CreateVersion7(),
            new JobNumber(12),
            Guid.CreateVersion7(),
            "Gizli-konu-0036",
            45_000m,
            new DateOnly(2026, 10, 3),
            new AllocationInput(AllocationTemplate.Recurring, 12, new Period(2026, 10)),
            Now
        );
        var userId = Guid.CreateVersion7();

        var entry = EventLogEntry.JobOpenedDirect(job, userId, Now);

        entry.Id.Version.ShouldBe(7);
        entry.OrganizationId.ShouldBe(job.OrganizationId);
        entry.EntityType.ShouldBe("job");
        entry.EntityId.ShouldBe(job.Id);
        entry.RelatedEntityId.ShouldBeNull();
        entry.Type.ShouldBe(EventLogType.JobOpened);
        entry.JobNumber.ShouldBe("İŞ-012");
        entry.AllocationTemplate.ShouldBe(AllocationTemplate.Recurring);
        entry.Installments.ShouldBe(12);
        entry.UserId.ShouldBe(userId);
        entry.OccurredAt.ShouldBe(Now);

        // Konu, tutar, müşteri ve geçmiş ay işareti yazılmaz.
        entry.Amount.ShouldBeNull();
        entry.PreviousAmount.ShouldBeNull();
        entry.RemainingAmount.ShouldBeNull();
        entry.PastMonthCorrection.ShouldBeNull();
        entry.Date.ShouldBeNull();
        entry.Period.ShouldBeNull();
        entry.ItemCount.ShouldBeNull();
        typeof(EventLogEntry)
            .GetProperties()
            .Where(p => p.PropertyType == typeof(string))
            .Select(p => (string?)p.GetValue(entry))
            .ShouldNotContain(v => v != null && v.Contains("Gizli-konu", StringComparison.Ordinal));
        typeof(EventLogEntry)
            .GetProperties()
            .Where(p => p.PropertyType == typeof(Guid) || p.PropertyType == typeof(Guid?))
            .Select(p => p.GetValue(entry))
            .ShouldNotContain(job.CustomerId);
    }

    [Fact]
    public void JobOpenedDirect_QuoteJobOrEmptyUser_Throws()
    {
        var won = Job.OpenFromQuote(
            Guid.CreateVersion7(),
            new JobNumber(1),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            100m,
            new DateOnly(2026, 12, 17),
            AllocationTemplate.OneTime,
            null,
            new Period(2026, 12),
            Now
        );
        Should.Throw<InvalidOperationException>(() =>
            EventLogEntry.JobOpenedDirect(won, Guid.CreateVersion7(), Now)
        );

        var direct = Job.OpenDirect(
            Guid.CreateVersion7(),
            new JobNumber(2),
            Guid.CreateVersion7(),
            "Konu",
            100m,
            new DateOnly(2026, 12, 17),
            new AllocationInput(AllocationTemplate.OneTime, null, new Period(2026, 12)),
            Now
        );
        Should.Throw<ArgumentException>(() =>
            EventLogEntry.JobOpenedDirect(direct, Guid.Empty, Now)
        );
    }
}
