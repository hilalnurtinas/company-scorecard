using System.Reflection;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.Domain.UnitTests.EventLog;

/// <summary>
/// Spec 0007, Req 7 (plan R1, katman a): olay satırı yalnız fabrikayla oluşur, dışarıdan değiştirilemez;
/// ek bilgi kod ve tarihtir, açıklama metni taşımaz.
/// </summary>
public sealed class EventLogEntryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 6);

    [Fact]
    public void EventLogEntry_NoPublicMutators()
    {
        var type = typeof(EventLogEntry);
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var setter = property.SetMethod;
            (setter is null || !setter.IsPublic).ShouldBeTrue(
                $"{property.Name} dışarıdan yazılamaz"
            );
        }

        type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName)
            .ShouldBeEmpty("örnek metodu (değiştirici) yok");
        type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).ShouldBeEmpty();
    }

    [Fact]
    public void QuoteCreated_DraftWithoutFromStatus()
    {
        var quote = NewQuote();
        var userId = Guid.CreateVersion7();

        var entry = EventLogEntry.QuoteCreated(quote, userId, Now);

        entry.Id.Version.ShouldBe(7);
        entry.OrganizationId.ShouldBe(quote.OrganizationId);
        entry.EntityType.ShouldBe("quote");
        entry.EntityId.ShouldBe(quote.Id);
        entry.Type.ShouldBe(EventLogType.Created);
        entry.FromStatus.ShouldBeNull();
        entry.ToStatus.ShouldBe(QuoteStatus.Draft);
        entry.Date.ShouldBeNull();
        entry.LossReason.ShouldBeNull();
        entry.UserId.ShouldBe(userId);
        entry.OccurredAt.ShouldBe(Now);
    }

    [Fact]
    public void QuoteTransitioned_SentLostAbandoned_DateAndReasonOnly()
    {
        var userId = Guid.CreateVersion7();
        var quote = NewQuote();
        quote.Send(Today.AddDays(-2), Now);
        var sent = EventLogEntry.QuoteTransitioned(quote, QuoteStatus.Draft, userId, Now);
        sent.Type.ShouldBe(EventLogType.Sent);
        sent.FromStatus.ShouldBe(QuoteStatus.Draft);
        sent.ToStatus.ShouldBe(QuoteStatus.Sent);
        sent.Date.ShouldBe(Today.AddDays(-2));
        sent.LossReason.ShouldBeNull();

        quote.Lose(LossReason.Other, "Zebercet gizli açıklama", Today, Now.AddMinutes(1));
        var lost = EventLogEntry.QuoteTransitioned(
            quote,
            QuoteStatus.Sent,
            userId,
            Now.AddMinutes(1)
        );
        lost.Type.ShouldBe(EventLogType.Lost);
        lost.FromStatus.ShouldBe(QuoteStatus.Sent);
        lost.ToStatus.ShouldBe(QuoteStatus.Lost);
        lost.Date.ShouldBe(Today);
        lost.LossReason.ShouldBe(LossReason.Other);
        lost.OccurredAt.ShouldBe(Now.AddMinutes(1));
        typeof(EventLogEntry)
            .GetProperties()
            .Where(p => p.PropertyType == typeof(string))
            .Select(p => (string?)p.GetValue(lost))
            .ShouldAllBe(v => v == null || !v.Contains("Zebercet"));

        var draft = NewQuote();
        draft.Abandon(null, Today, Now);
        var abandoned = EventLogEntry.QuoteTransitioned(draft, QuoteStatus.Draft, userId, Now);
        abandoned.Type.ShouldBe(EventLogType.Abandoned);
        abandoned.Date.ShouldBe(Today);
    }

    [Fact]
    public void QuoteTransitioned_NotATransition_Throws()
    {
        var quote = NewQuote();
        Should.Throw<InvalidOperationException>(() =>
            EventLogEntry.QuoteTransitioned(quote, QuoteStatus.Draft, Guid.CreateVersion7(), Now)
        );
        Should.Throw<ArgumentException>(() => EventLogEntry.QuoteCreated(quote, Guid.Empty, Now));
    }

    /// <summary>Spec 0011 — AC-10 (Req 12): kazanma olayı ek bilgisiyle; başka olaylarda bu alanlar yok.</summary>
    [Fact]
    public void QuoteWon_SentAndRevised_JobDetailsAndWinDate()
    {
        var userId = Guid.CreateVersion7();
        var quote = NewQuote();
        quote.Send(Today.AddDays(-2), Now);
        var sent = EventLogEntry.QuoteTransitioned(quote, QuoteStatus.Draft, userId, Now);
        sent.JobNumber.ShouldBeNull();
        sent.AllocationTemplate.ShouldBeNull();
        sent.Installments.ShouldBeNull();

        quote.Win(Today.AddDays(-1), Now.AddMinutes(2));
        var won = EventLogEntry.QuoteWon(
            quote,
            QuoteStatus.Sent,
            "İŞ-001",
            AllocationTemplate.EqualInstallments,
            6,
            userId,
            Now.AddMinutes(2)
        );

        won.Id.Version.ShouldBe(7);
        won.OrganizationId.ShouldBe(quote.OrganizationId);
        won.EntityType.ShouldBe("quote");
        won.EntityId.ShouldBe(quote.Id);
        won.Type.ShouldBe(EventLogType.Won);
        won.FromStatus.ShouldBe(QuoteStatus.Sent);
        won.ToStatus.ShouldBe(QuoteStatus.Won);
        won.Date.ShouldBe(Today.AddDays(-1));
        won.LossReason.ShouldBeNull();
        won.RevisionNo.ShouldBeNull();
        won.JobNumber.ShouldBe("İŞ-001");
        won.AllocationTemplate.ShouldBe(AllocationTemplate.EqualInstallments);
        won.Installments.ShouldBe(6);
        won.UserId.ShouldBe(userId);
        won.OccurredAt.ShouldBe(Now.AddMinutes(2));

        var revised = NewQuote();
        revised.Send(Today.AddDays(-3), Now);
        revised.OpenRevision(Today, Now);
        revised.Win(Today, Now);
        var oneTime = EventLogEntry.QuoteWon(
            revised,
            QuoteStatus.Revised,
            "İŞ-002",
            AllocationTemplate.OneTime,
            1,
            userId,
            Now
        );
        oneTime.FromStatus.ShouldBe(QuoteStatus.Revised);
        oneTime.AllocationTemplate.ShouldBe(AllocationTemplate.OneTime);
        oneTime.Installments.ShouldBe(1);
        oneTime.Date.ShouldBe(Today);
    }

    [Fact]
    public void QuoteWon_NotWonOrNotAllowed_Throws()
    {
        var userId = Guid.CreateVersion7();
        var sent = NewQuote();
        sent.Send(Today, Now);
        Should.Throw<InvalidOperationException>(() =>
            EventLogEntry.QuoteWon(
                sent,
                QuoteStatus.Draft,
                "İŞ-001",
                AllocationTemplate.OneTime,
                1,
                userId,
                Now
            )
        );

        sent.Win(Today, Now);
        Should.Throw<InvalidOperationException>(() =>
            EventLogEntry.QuoteWon(
                sent,
                QuoteStatus.Draft,
                "İŞ-001",
                AllocationTemplate.OneTime,
                1,
                userId,
                Now
            )
        );
        Should.Throw<InvalidOperationException>(() =>
            EventLogEntry.QuoteTransitioned(sent, QuoteStatus.Sent, userId, Now)
        );
        Should.Throw<ArgumentException>(() =>
            EventLogEntry.QuoteWon(
                sent,
                QuoteStatus.Sent,
                " ",
                AllocationTemplate.OneTime,
                1,
                userId,
                Now
            )
        );
        Should.Throw<ArgumentException>(() =>
            EventLogEntry.QuoteWon(
                sent,
                QuoteStatus.Sent,
                "İŞ-001",
                AllocationTemplate.OneTime,
                1,
                Guid.Empty,
                Now
            )
        );
    }

    private static Quote NewQuote() =>
        Quote.Create(
            Guid.CreateVersion7(),
            new QuoteNumber(2026, 3),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            new("Konu", QuoteAmount.Parse("10"), Today.AddDays(-5), null, null),
            Now
        );
}
