using CompanyScorecard.Domain.EventLog;

namespace CompanyScorecard.Domain.UnitTests.EventLog;

/// <summary>Spec 0021 — Req 10 / AC-2: aktarım olayı yalnız sayı, kullanıcı ve zaman taşır (KVKK).</summary>
public sealed class CustomerImportEventLogEntryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Org = Guid.CreateVersion7();
    private static readonly Guid User = Guid.CreateVersion7();

    [Fact]
    public void CustomersImported_CountUserTimeOnly()
    {
        var importId = Guid.CreateVersion7();

        var entry = EventLogEntry.CustomersImported(Org, importId, 312, User, Now);

        entry.Type.ShouldBe(EventLogType.CustomersImported);
        entry.EntityType.ShouldBe(EventLogEntry.CustomerImportEntityType);
        entry.EntityId.ShouldBe(importId);
        entry.OrganizationId.ShouldBe(Org);
        entry.ItemCount.ShouldBe(312);
        entry.UserId.ShouldBe(User);
        entry.OccurredAt.ShouldBe(Now);
        entry.Amount.ShouldBeNull();
        entry.Date.ShouldBeNull();
        entry.RelatedEntityId.ShouldBeNull();
    }

    [Fact]
    public void CustomersImported_ZeroCountOrEmptyIds_Rejected()
    {
        Should.Throw<ArgumentOutOfRangeException>(() =>
            EventLogEntry.CustomersImported(Org, Guid.CreateVersion7(), 0, User, Now)
        );
        Should.Throw<ArgumentException>(() =>
            EventLogEntry.CustomersImported(Guid.Empty, Guid.CreateVersion7(), 1, User, Now)
        );
        Should.Throw<ArgumentException>(() =>
            EventLogEntry.CustomersImported(Org, Guid.Empty, 1, User, Now)
        );
        Should.Throw<ArgumentException>(() =>
            EventLogEntry.CustomersImported(Org, Guid.CreateVersion7(), 1, Guid.Empty, Now)
        );
    }

    // Spec 0022 Req 6: teklif aktarım olayı aynı biçimde (yalnız sayı).
    [Fact]
    public void QuotesImported_CountUserTimeOnly()
    {
        var importId = Guid.CreateVersion7();

        var entry = EventLogEntry.QuotesImported(Org, importId, 148, User, Now);

        entry.Type.ShouldBe(EventLogType.QuotesImported);
        entry.EntityType.ShouldBe(EventLogEntry.QuoteImportEntityType);
        entry.EntityId.ShouldBe(importId);
        entry.ItemCount.ShouldBe(148);
        entry.Amount.ShouldBeNull();
        Should.Throw<ArgumentOutOfRangeException>(() =>
            EventLogEntry.QuotesImported(Org, importId, 0, User, Now)
        );
    }

    // Spec 0023 Req 6: gider aktarım olayı aynı biçimde (yalnız sayı).
    [Fact]
    public void ExpensesImported_CountUserTimeOnly()
    {
        var importId = Guid.CreateVersion7();

        var entry = EventLogEntry.ExpensesImported(Org, importId, 612, User, Now);

        entry.Type.ShouldBe(EventLogType.ExpensesImported);
        entry.EntityType.ShouldBe(EventLogEntry.ExpenseImportEntityType);
        entry.ItemCount.ShouldBe(612);
        entry.Amount.ShouldBeNull();
    }
}
