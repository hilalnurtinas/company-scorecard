using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.Domain.UnitTests.Quotes;

/// <summary>Spec 0006, Req 1, 2, 4: TASLAK + R0, alan düzeltmesi ve sınırları, TASLAK düzenleme.</summary>
public sealed class QuoteTests
{
    private static readonly Guid OrganizationId = Guid.CreateVersion7();
    private static readonly Guid CustomerId = Guid.CreateVersion7();
    private static readonly Guid AssigneeId = Guid.CreateVersion7();

    // 2026-12-06 12:00 İstanbul.
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 6);

    [Fact]
    public void Create_Valid_DraftR0WithNumberAndSearchKey()
    {
        var quote = Create(
            new(
                "  Çatı   İzolasyonu ",
                Amount("1.250.000,50"),
                Today,
                Today.AddDays(30),
                "  Not\nikinci satır  "
            )
        );

        quote.Status.ShouldBe(QuoteStatus.Draft);
        quote.Number.ShouldBe("TKF-2026-007");
        quote.Id.Version.ShouldBe(7);
        quote.OrganizationId.ShouldBe(OrganizationId);
        quote.CustomerId.ShouldBe(CustomerId);
        quote.AssigneeUserId.ShouldBe(AssigneeId);
        quote.CreatedAt.ShouldBe(Now);
        quote.UpdatedAt.ShouldBe(Now);
        quote.Revisions.Count.ShouldBe(1);
        var r0 = quote.CurrentRevision;
        r0.RevisionNo.ShouldBe(0);
        r0.Label.ShouldBe("R0");
        r0.OrganizationId.ShouldBe(OrganizationId);
        r0.QuoteId.ShouldBe(quote.Id);
        r0.Subject.ShouldBe("Çatı İzolasyonu");
        r0.Amount.ShouldBe(1_250_000.50m);
        r0.QuoteDate.ShouldBe(Today);
        r0.ValidUntil.ShouldBe(Today.AddDays(30));
        r0.Note.ShouldBe("Not\nikinci satır");
        quote.SearchKey.ShouldBe("tkf-2026-007\ncati izolasyonu");
    }

    [Fact]
    public void Create_Boundaries_Accepted()
    {
        var quote = Create(
            new(new string('k', 200), Amount("0,01"), Today, Today, new string('n', 2000))
        );

        quote.CurrentRevision.Subject.Length.ShouldBe(200);
        quote.CurrentRevision.Note!.Length.ShouldBe(2000);
        quote.CurrentRevision.ValidUntil.ShouldBe(Today);
    }

    [Fact]
    public void Create_BlankNote_NotEntered() =>
        Create(new("Konu", Amount("1"), Today, null, "   ")).CurrentRevision.Note.ShouldBeNull();

    [Theory]
    [InlineData("subject-empty")]
    [InlineData("subject-201")]
    [InlineData("note-2001")]
    [InlineData("date-tomorrow")]
    [InlineData("valid-before-date")]
    public void Create_OutOfRules_Throws(string rule)
    {
        QuoteContent content = rule switch
        {
            "subject-empty" => new("   ", Amount("1"), Today, null, null),
            "subject-201" => new(
                "Zebercet " + new string('k', 192),
                Amount("1"),
                Today,
                null,
                null
            ),
            "note-2001" => new(
                "Zebercet konusu",
                Amount("1"),
                Today,
                null,
                "Zebercet " + new string('n', 1992)
            ),
            "date-tomorrow" => new("Zebercet konusu", Amount("1"), Today.AddDays(1), null, null),
            "valid-before-date" => new(
                "Zebercet konusu",
                Amount("1"),
                Today,
                Today.AddDays(-1),
                null
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(rule)),
        };

        var exception = Should.Throw<ArgumentException>(() => Create(content));
        exception.Message.ShouldNotContain("Zebercet");
    }

    [Fact]
    public void Create_PastQuoteDate_Accepted() =>
        Create(new("Konu", Amount("1"), new DateOnly(2020, 1, 1), null, null))
            .CurrentRevision.QuoteDate.ShouldBe(new DateOnly(2020, 1, 1));

    [Fact]
    public void UpdateDraft_ChangesR0InPlace_NumberAndRevisionUnchanged()
    {
        var quote = Create(new("Eski konu", Amount("10"), Today, null, null));
        var r0 = quote.CurrentRevision;
        var later = Now.AddMinutes(5);
        var otherCustomer = Guid.CreateVersion7();
        var otherAssignee = Guid.CreateVersion7();

        quote.UpdateDraft(
            otherCustomer,
            otherAssignee,
            new("Yeni  konu", Amount("20,25"), Today.AddDays(-3), Today, "Yeni not"),
            later
        );

        quote.Number.ShouldBe("TKF-2026-007");
        quote.Revisions.Count.ShouldBe(1);
        quote.CurrentRevision.ShouldBeSameAs(r0);
        r0.RevisionNo.ShouldBe(0);
        r0.Subject.ShouldBe("Yeni konu");
        r0.Amount.ShouldBe(20.25m);
        r0.QuoteDate.ShouldBe(Today.AddDays(-3));
        r0.ValidUntil.ShouldBe(Today);
        r0.Note.ShouldBe("Yeni not");
        quote.CustomerId.ShouldBe(otherCustomer);
        quote.AssigneeUserId.ShouldBe(otherAssignee);
        quote.UpdatedAt.ShouldBe(later);
        quote.CreatedAt.ShouldBe(Now);
        quote.SearchKey.ShouldBe("tkf-2026-007\nyeni konu");
    }

    [Fact]
    public void UpdateDraft_InvalidContent_NothingChanges()
    {
        var quote = Create(new("Eski konu", Amount("10"), Today, null, null));

        Should.Throw<ArgumentException>(() =>
            quote.UpdateDraft(
                Guid.CreateVersion7(),
                AssigneeId,
                new("Yeni", Amount("20"), Today, Today.AddDays(-1), null),
                Now.AddMinutes(1)
            )
        );

        quote.CurrentRevision.Subject.ShouldBe("Eski konu");
        quote.CustomerId.ShouldBe(CustomerId);
        quote.UpdatedAt.ShouldBe(Now);
    }

    [Fact]
    public void Today_UsesIstanbulCalendar()
    {
        // 2026-12-06 22:30 UTC = 2026-12-07 01:30 İstanbul: yarın sayılan tarih İstanbul'da bugündür.
        var lateUtc = new DateTimeOffset(2026, 12, 6, 22, 30, 0, TimeSpan.Zero);

        OrganizationClock.Today(lateUtc).ShouldBe(new DateOnly(2026, 12, 7));
        var quote = Quote.Create(
            OrganizationId,
            new QuoteNumber(2026, 1),
            CustomerId,
            AssigneeId,
            new("Konu", Amount("1"), new DateOnly(2026, 12, 7), null, null),
            lateUtc
        );
        quote.CurrentRevision.QuoteDate.ShouldBe(new DateOnly(2026, 12, 7));
    }

    private static QuoteAmount Amount(string text) => QuoteAmount.Parse(text);

    private static Quote Create(QuoteContent content) =>
        Quote.Create(
            OrganizationId,
            new QuoteNumber(2026, 7),
            CustomerId,
            AssigneeId,
            content,
            Now
        );
}
