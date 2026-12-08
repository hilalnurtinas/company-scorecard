using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.Domain.UnitTests.Quotes;

/// <summary>
/// Spec 0008 — revizyon zinciri (BR-3): revizyon açma son gönderilmiş sürümün kopyasıdır ve numara
/// boşluksuz artar (AC-1); taslak yalnız sürüm alanlarıyla düzenlenir (AC-2); gönderim donar ve geçerli
/// sürüm olur, tarih kuralları (AC-3); REVİZYONDA kapanır, taslak gönderilmedi kalır (AC-4); geçersiz
/// geçişler (AC-5); gönderilmiş sürümü değiştiren yol yok (AC-6, katman a); geçerli tutar (AC-7);
/// revizyon olayları (AC-10).
/// </summary>
public sealed class QuoteRevisionTests
{
    private static readonly Guid OrganizationId = Guid.CreateVersion7();

    // 2026-12-08 12:00 İstanbul.
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 8);
    private static readonly DateOnly QuoteDate = Today.AddDays(-10);

    [Fact]
    public void OpenRevision_Sent_RevisedWithCopyAndNextNumber()
    {
        var quote = Sent(Today.AddDays(-7), "100.000", "Bir not");
        var r0 = quote.CurrentRevision;
        var later = Now.AddMinutes(5);

        quote.OpenRevision(Today, later);

        quote.Status.ShouldBe(QuoteStatus.Revised);
        quote.UpdatedAt.ShouldBe(later);
        quote.Revisions.Count.ShouldBe(2);
        quote.CurrentRevisionNo.ShouldBe(0);
        quote.CurrentRevision.ShouldBeSameAs(r0);
        var draft = quote.DraftRevision.ShouldNotBeNull();
        draft.RevisionNo.ShouldBe(1);
        draft.Label.ShouldBe("R1");
        draft.IsSent.ShouldBeFalse();
        draft.Id.ShouldNotBe(r0.Id);
        draft.QuoteId.ShouldBe(quote.Id);
        draft.OrganizationId.ShouldBe(OrganizationId);
        (draft.Subject, draft.Amount, draft.QuoteDate, draft.ValidUntil, draft.Note).ShouldBe(
            (r0.Subject, r0.Amount, r0.QuoteDate, r0.ValidUntil, r0.Note)
        );
        quote.SentDate.ShouldBe(Today.AddDays(-7));
        quote.LastSentDate.ShouldBe(Today.AddDays(-7));
    }

    [Fact]
    public void OpenRevision_AfterEachSend_NumbersWithoutGap()
    {
        var quote = Sent(Today.AddDays(-7));

        for (var expected = 1; expected <= 4; expected++)
        {
            quote.OpenRevision(Today, Now);
            quote.DraftRevision!.RevisionNo.ShouldBe(expected);
            quote.SendRevision(Today, Now);
            quote.CurrentRevisionNo.ShouldBe(expected);
        }

        quote.Revisions.Select(r => r.RevisionNo).ShouldBe([0, 1, 2, 3, 4]);
        quote.Revisions.ShouldAllBe(r => r.IsSent);
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("revised")]
    [InlineData("lost")]
    [InlineData("abandoned")]
    public void OpenRevision_NotSent_ThrowsUnchanged(string from)
    {
        var quote = From(from);
        var before = (
            quote.Status,
            quote.Revisions.Count,
            quote.CurrentRevisionNo,
            quote.UpdatedAt
        );

        Should.Throw<InvalidOperationException>(() => quote.OpenRevision(Today, Now.AddHours(1)));

        (quote.Status, quote.Revisions.Count, quote.CurrentRevisionNo, quote.UpdatedAt).ShouldBe(
            before
        );
    }

    [Fact]
    public void OpenRevision_FutureDate_ThrowsUnchanged()
    {
        var quote = Sent(Today);

        Should.Throw<ArgumentOutOfRangeException>(() => quote.OpenRevision(Today.AddDays(1), Now));

        quote.Status.ShouldBe(QuoteStatus.Sent);
        quote.Revisions.Count.ShouldBe(1);
    }

    /// <summary>Plan 0008 A-5: açma tarihi yalnız "bugünden ileri olamaz" kuralına tabidir.</summary>
    [Fact]
    public void OpenRevision_PastDate_OnlyFutureRuleApplies()
    {
        var quote = Sent(Today.AddDays(-2));

        Quote.CheckRevisionOpenDate(Today, Today).ShouldBeNull();
        Quote
            .CheckRevisionOpenDate(Today.AddDays(1), Today)
            .ShouldBe(QuoteTransitionDateError.Future);
        quote.OpenRevision(QuoteDate.AddDays(-30), Now);

        quote.Status.ShouldBe(QuoteStatus.Revised);
        quote.LastSentDate.ShouldBe(Today.AddDays(-2));
    }

    [Fact]
    public void UpdateRevision_Draft_OnlyDraftChanges()
    {
        var quote = Revised(Today.AddDays(-3));
        var r0 = quote.CurrentRevision;
        var r0Before = (r0.Subject, r0.Amount, r0.ValidUntil, r0.Note);
        var searchKey = quote.SearchKey;
        var later = Now.AddMinutes(9);

        quote.UpdateRevision(
            new("  Yeni   konu ", QuoteAmount.Parse("120.000"), QuoteDate, Today, "  Yeni not "),
            later
        );

        var draft = quote.DraftRevision!;
        (draft.Subject, draft.Amount, draft.ValidUntil, draft.Note).ShouldBe(
            ("Yeni konu", 120_000m, (DateOnly?)Today, "Yeni not")
        );
        (r0.Subject, r0.Amount, r0.ValidUntil, r0.Note).ShouldBe(r0Before);
        quote.CurrentRevision.Amount.ShouldBe(100_000m);
        quote.SearchKey.ShouldBe(searchKey);
        quote.UpdatedAt.ShouldBe(later);
    }

    [Fact]
    public void UpdateRevision_QuoteDateChanged_ThrowsUnchanged()
    {
        var quote = Revised(Today.AddDays(-3));

        Should.Throw<ArgumentException>(() =>
            quote.UpdateRevision(
                new("Konu", QuoteAmount.Parse("5"), QuoteDate.AddDays(1), null, null),
                Now
            )
        );

        quote.DraftRevision!.Amount.ShouldBe(100_000m);
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("sent")]
    [InlineData("lost")]
    public void UpdateRevision_NotRevised_Throws(string from)
    {
        var quote = From(from);
        var amounts = quote.Revisions.Select(r => r.Amount).ToArray();

        Should.Throw<InvalidOperationException>(() =>
            quote.UpdateRevision(new("Konu", QuoteAmount.Parse("5"), QuoteDate, null, null), Now)
        );

        quote.Revisions.Select(r => r.Amount).ShouldBe(amounts);
    }

    [Fact]
    public void SendRevision_Revised_SentFrozenAndCurrent()
    {
        var quote = Revised(Today.AddDays(-7));
        quote.UpdateRevision(
            new("Yeni konu", QuoteAmount.Parse("120.000"), QuoteDate, null, null),
            Now
        );
        var later = Now.AddMinutes(30);

        quote.SendRevision(Today.AddDays(-3), later);

        quote.Status.ShouldBe(QuoteStatus.Sent);
        quote.CurrentRevisionNo.ShouldBe(1);
        quote.CurrentRevision.Amount.ShouldBe(120_000m);
        quote.CurrentRevision.SentDate.ShouldBe(Today.AddDays(-3));
        quote.LastSentDate.ShouldBe(Today.AddDays(-3));
        quote.SentDate.ShouldBe(Today.AddDays(-7));
        quote.DraftRevision.ShouldBeNull();
        quote.SearchKey.ShouldContain("yeni konu");
        quote.UpdatedAt.ShouldBe(later);

        // Donmuş sürüm hiçbir yolla değişmez.
        Should.Throw<InvalidOperationException>(() =>
            quote.UpdateRevision(new("X", QuoteAmount.Parse("1"), QuoteDate, null, null), Now)
        );
        Should.Throw<InvalidOperationException>(() =>
            quote.UpdateDraft(
                quote.CustomerId,
                quote.AssigneeUserId,
                new("X", QuoteAmount.Parse("1"), QuoteDate, null, null),
                Now
            )
        );
        quote.Revisions.ShouldAllBe(r => r.IsSent);
    }

    [Fact]
    public void SendRevision_ViaSend_SameAsSendRevision()
    {
        var quote = Revised(Today.AddDays(-2));

        quote.Send(Today, Now);

        quote.Status.ShouldBe(QuoteStatus.Sent);
        quote.CurrentRevisionNo.ShouldBe(1);
        quote.SentDate.ShouldBe(Today.AddDays(-2));
        quote.LastSentDate.ShouldBe(Today);
    }

    [Theory]
    [InlineData(-3, null)]
    [InlineData(0, null)]
    [InlineData(-2, null)]
    [InlineData(1, QuoteTransitionDateError.Future)]
    [InlineData(-4, QuoteTransitionDateError.BeforeSentDate)]
    public void SendRevision_DateRules(int offset, QuoteTransitionDateError? error)
    {
        var quote = Revised(Today.AddDays(-3));
        var date = Today.AddDays(offset);

        quote.CheckTransitionDate(date, Today).ShouldBe(error);
        if (error is null)
        {
            quote.SendRevision(date, Now);
            quote.CurrentRevision.SentDate.ShouldBe(date);
            return;
        }

        Should.Throw<ArgumentOutOfRangeException>(() => quote.SendRevision(date, Now));
        quote.Status.ShouldBe(QuoteStatus.Revised);
        quote.DraftRevision!.IsSent.ShouldBeFalse();
        quote.CurrentRevisionNo.ShouldBe(0);
    }

    [Fact]
    public void SendRevision_PreviousRevisionDate_IsLowerBound()
    {
        var quote = Revised(Today.AddDays(-9));
        quote.SendRevision(Today.AddDays(-4), Now);
        quote.OpenRevision(Today, Now);

        quote
            .CheckTransitionDate(Today.AddDays(-5), Today)
            .ShouldBe(QuoteTransitionDateError.BeforeSentDate);
        quote.CheckTransitionDate(Today.AddDays(-4), Today).ShouldBeNull();
    }

    [Theory]
    [InlineData("lost")]
    [InlineData("abandoned")]
    public void CloseRevised_DraftStaysUnsent(string close)
    {
        var quote = Revised(Today.AddDays(-5));
        quote
            .CheckTransitionDate(Today.AddDays(-6), Today)
            .ShouldBe(QuoteTransitionDateError.BeforeSentDate);

        if (close == "lost")
        {
            quote.Lose(LossReason.Price, null, Today.AddDays(-5), Now);
        }
        else
        {
            quote.Abandon(null, Today.AddDays(-5), Now);
        }

        quote.Status.ShouldBe(close == "lost" ? QuoteStatus.Lost : QuoteStatus.Abandoned);
        quote.Revisions.Count.ShouldBe(2);
        quote.CurrentRevisionNo.ShouldBe(0);
        var draft = quote.LatestRevision;
        draft.IsSent.ShouldBeFalse();
        QuoteRevisionStates.Of(quote.Status, draft.SentDate).ShouldBe(QuoteRevisionState.Unsent);
        QuoteRevisionStates
            .Of(quote.Status, quote.CurrentRevision.SentDate)
            .ShouldBe(QuoteRevisionState.Sent);
        Should.Throw<InvalidOperationException>(() => quote.SendRevision(Today, Now));
        Should.Throw<InvalidOperationException>(() => quote.OpenRevision(Today, Now));
    }

    [Fact]
    public void RevisionStates_ByQuoteStatusAndSentDate()
    {
        QuoteRevisionStates.Of(QuoteStatus.Draft, null).ShouldBe(QuoteRevisionState.Draft);
        QuoteRevisionStates.Of(QuoteStatus.Revised, null).ShouldBe(QuoteRevisionState.Draft);
        QuoteRevisionStates.Of(QuoteStatus.Revised, Today).ShouldBe(QuoteRevisionState.Sent);
        QuoteRevisionStates.Of(QuoteStatus.Lost, null).ShouldBe(QuoteRevisionState.Unsent);
        QuoteRevisionStates.Of(QuoteStatus.Abandoned, null).ShouldBe(QuoteRevisionState.Unsent);
        QuoteRevisionStates.Of(QuoteStatus.Abandoned, Today).ShouldBe(QuoteRevisionState.Sent);
    }

    [Fact]
    public void QuoteRevision_NoPublicMutators()
    {
        typeof(QuoteRevision)
            .GetProperties()
            .Where(p => p.SetMethod is { IsPublic: true })
            .ShouldBeEmpty();
        typeof(QuoteRevision)
            .GetMethods(
                System.Reflection.BindingFlags.Public
                    | System.Reflection.BindingFlags.Instance
                    | System.Reflection.BindingFlags.DeclaredOnly
            )
            .Where(m => !m.IsSpecialName)
            .ShouldBeEmpty();
    }

    [Fact]
    public void RevisionEvents_OpenAndSend_TypeNumberAndDate()
    {
        var quote = Sent(Today.AddDays(-7));
        var userId = Guid.CreateVersion7();

        quote.OpenRevision(Today, Now);
        var opened = EventLogEntry.QuoteTransitioned(quote, QuoteStatus.Sent, userId, Now);
        opened.Type.ShouldBe(EventLogType.RevisionOpened);
        (opened.FromStatus, opened.ToStatus).ShouldBe(
            ((QuoteStatus?)QuoteStatus.Sent, QuoteStatus.Revised)
        );
        opened.RevisionNo.ShouldBe(1);
        opened.Date.ShouldBeNull();
        opened.LossReason.ShouldBeNull();

        quote.SendRevision(Today.AddDays(-2), Now);
        var sent = EventLogEntry.QuoteTransitioned(quote, QuoteStatus.Revised, userId, Now);
        sent.Type.ShouldBe(EventLogType.RevisionSent);
        (sent.FromStatus, sent.ToStatus).ShouldBe(
            ((QuoteStatus?)QuoteStatus.Revised, QuoteStatus.Sent)
        );
        sent.RevisionNo.ShouldBe(1);
        sent.Date.ShouldBe(Today.AddDays(-2));

        quote.OpenRevision(Today, Now);
        quote.Lose(LossReason.Timing, null, Today, Now);
        var lost = EventLogEntry.QuoteTransitioned(quote, QuoteStatus.Revised, userId, Now);
        lost.Type.ShouldBe(EventLogType.Lost);
        lost.RevisionNo.ShouldBeNull();
        lost.LossReason.ShouldBe(LossReason.Timing);

        // İlk gönderim ve oluşturma sürüm numarası taşımaz.
        var draft = Draft();
        EventLogEntry.QuoteCreated(draft, userId, Now).RevisionNo.ShouldBeNull();
        draft.Send(Today, Now);
        var firstSend = EventLogEntry.QuoteTransitioned(draft, QuoteStatus.Draft, userId, Now);
        firstSend.Type.ShouldBe(EventLogType.Sent);
        firstSend.RevisionNo.ShouldBeNull();
    }

    private static Quote Draft(string amount = "100.000", string? note = null) =>
        Quote.Create(
            OrganizationId,
            new QuoteNumber(2026, 1),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            new("Konu", QuoteAmount.Parse(amount), QuoteDate, Today, note),
            Now
        );

    private static Quote Sent(DateOnly sentDate, string amount = "100.000", string? note = null)
    {
        var quote = Draft(amount, note);
        quote.Send(sentDate, Now);
        return quote;
    }

    private static Quote Revised(DateOnly sentDate)
    {
        var quote = Sent(sentDate);
        quote.OpenRevision(Today, Now);
        return quote;
    }

    private static Quote From(string status)
    {
        switch (status)
        {
            case "draft":
                return Draft();
            case "sent":
                return Sent(Today);
            case "revised":
                return Revised(Today);
            case "lost":
                var lost = Sent(Today);
                lost.Lose(LossReason.Price, null, Today, Now);
                return lost;
            case "abandoned":
                var abandoned = Draft();
                abandoned.Abandon(null, Today, Now);
                return abandoned;
            default:
                throw new ArgumentOutOfRangeException(nameof(status));
        }
    }
}
