using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.Domain.UnitTests.Quotes;

/// <summary>
/// Spec 0007, Req 1–4 (BR-1, BR-2): izinli geçiş tablosu, geçiş tarihi kuralları, kayıp nedeni ve
/// açıklama, kapanış bilgisi; geçersiz geçişte teklif değişmez.
/// </summary>
public sealed class QuoteTransitionTests
{
    private static readonly Guid OrganizationId = Guid.CreateVersion7();

    // 2026-12-06 12:00 İstanbul.
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 6);
    private static readonly DateOnly QuoteDate = Today.AddDays(-10);

    [Fact]
    public void IsAllowed_Table_OnlyTenTransitions()
    {
        var allowed = new HashSet<(QuoteStatus, QuoteStatus)>
        {
            (QuoteStatus.Draft, QuoteStatus.Sent),
            (QuoteStatus.Draft, QuoteStatus.Abandoned),
            (QuoteStatus.Sent, QuoteStatus.Lost),
            (QuoteStatus.Sent, QuoteStatus.Abandoned),
            (QuoteStatus.Sent, QuoteStatus.Revised),
            (QuoteStatus.Revised, QuoteStatus.Sent),
            (QuoteStatus.Revised, QuoteStatus.Lost),
            (QuoteStatus.Revised, QuoteStatus.Abandoned),
            (QuoteStatus.Sent, QuoteStatus.Won),
            (QuoteStatus.Revised, QuoteStatus.Won),
        };

        foreach (var from in Enum.GetValues<QuoteStatus>())
        {
            foreach (var to in Enum.GetValues<QuoteStatus>())
            {
                QuoteTransition
                    .IsAllowed(from, to)
                    .ShouldBe(allowed.Contains((from, to)), $"{from} → {to}");
            }
        }

        QuoteTransition.All.ToHashSet().SetEquals(allowed).ShouldBeTrue();
    }

    [Fact]
    public void Statuses_ClosedHaveNoOutgoingTransition_OpenIsSentAndRevised()
    {
        foreach (var closed in QuoteStatuses.Closed)
        {
            QuoteTransition.All.ShouldNotContain(t => t.From == closed);
        }

        QuoteStatuses.Open.ShouldBe([QuoteStatus.Sent, QuoteStatus.Revised]);
        QuoteStatuses.IsOpen(QuoteStatus.Sent).ShouldBeTrue();
        QuoteStatuses.IsOpen(QuoteStatus.Revised).ShouldBeTrue();
        QuoteStatuses.IsOpen(QuoteStatus.Draft).ShouldBeFalse();
        QuoteStatuses.IsOpen(QuoteStatus.Lost).ShouldBeFalse();
        QuoteStatuses.IsOpen(QuoteStatus.Abandoned).ShouldBeFalse();
    }

    [Fact]
    public void Send_Draft_SentWithDateAndUpdatedAt()
    {
        var quote = Draft();
        var later = Now.AddMinutes(3);

        quote.Send(Today, later);

        quote.Status.ShouldBe(QuoteStatus.Sent);
        quote.SentDate.ShouldBe(Today);
        quote.ClosedDate.ShouldBeNull();
        quote.LossReason.ShouldBeNull();
        quote.ClosingNote.ShouldBeNull();
        quote.UpdatedAt.ShouldBe(later);
    }

    [Fact]
    public void Send_QuoteDateBoundary_Accepted()
    {
        var quote = Draft();
        quote.Send(QuoteDate, Now);
        quote.SentDate.ShouldBe(QuoteDate);
    }

    [Theory]
    [InlineData(1, QuoteTransitionDateError.Future)]
    [InlineData(-11, QuoteTransitionDateError.BeforeQuoteDate)]
    public void Send_DateOutOfRules_RejectedUnchanged(int offset, QuoteTransitionDateError error)
    {
        var quote = Draft();
        var date = Today.AddDays(offset);

        quote.CheckTransitionDate(date, Today).ShouldBe(error);
        Should.Throw<ArgumentOutOfRangeException>(() => quote.Send(date, Now.AddMinutes(1)));

        quote.Status.ShouldBe(QuoteStatus.Draft);
        quote.SentDate.ShouldBeNull();
        quote.UpdatedAt.ShouldBe(Now);
    }

    [Fact]
    public void Send_UpdateDraftAfterwards_Throws()
    {
        var quote = Draft();
        quote.Send(Today, Now);

        Should.Throw<InvalidOperationException>(() =>
            quote.UpdateDraft(
                quote.CustomerId,
                quote.AssigneeUserId,
                new("Yeni", QuoteAmount.Parse("2"), Today, null, null),
                Now
            )
        );
        quote.CurrentRevision.Subject.ShouldBe("Konu");
    }

    [Theory]
    [InlineData(LossReason.Price, null)]
    [InlineData(LossReason.Competitor, "  Rakip daha ucuz.  ")]
    [InlineData(LossReason.Timing, "")]
    [InlineData(LossReason.Other, "Proje iptal edildi.")]
    public void Lose_Sent_LostWithReason(LossReason reason, string? note)
    {
        var quote = Sent(Today.AddDays(-4));
        var later = Now.AddMinutes(7);

        quote.Lose(reason, note, Today.AddDays(-4), later);

        quote.Status.ShouldBe(QuoteStatus.Lost);
        quote.LossReason.ShouldBe(reason);
        quote.ClosingNote.ShouldBe(QuoteTransition.NormalizeNote(note));
        quote.ClosedDate.ShouldBe(Today.AddDays(-4));
        quote.SentDate.ShouldBe(Today.AddDays(-4));
        quote.UpdatedAt.ShouldBe(later);
    }

    [Fact]
    public void Lose_NoteBoundary_500AcceptedAnd501Rejected()
    {
        var accepted = Sent(Today);
        accepted.Lose(LossReason.Price, new string('a', 500), Today, Now);
        accepted.ClosingNote!.Length.ShouldBe(500);

        var rejected = Sent(Today);
        var exception = Should.Throw<ArgumentException>(() =>
            rejected.Lose(LossReason.Price, "Zebercet " + new string('a', 492), Today, Now)
        );
        exception.Message.ShouldNotContain("Zebercet");
        rejected.Status.ShouldBe(QuoteStatus.Sent);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void Lose_OtherWithoutNote_RejectedUnchanged(string? note)
    {
        var quote = Sent(Today);

        Should.Throw<ArgumentException>(() => quote.Lose(LossReason.Other, note, Today, Now));

        quote.Status.ShouldBe(QuoteStatus.Sent);
        quote.LossReason.ShouldBeNull();
    }

    [Theory]
    [InlineData(1, QuoteTransitionDateError.Future)]
    [InlineData(-3, QuoteTransitionDateError.BeforeSentDate)]
    public void Lose_DateOutOfRules_RejectedUnchanged(int offset, QuoteTransitionDateError error)
    {
        var quote = Sent(Today.AddDays(-2));
        var date = Today.AddDays(offset);

        quote.CheckTransitionDate(date, Today).ShouldBe(error);
        Should.Throw<ArgumentOutOfRangeException>(() =>
            quote.Lose(LossReason.Price, null, date, Now)
        );
        quote.Status.ShouldBe(QuoteStatus.Sent);
        quote.ClosedDate.ShouldBeNull();
    }

    [Fact]
    public void Abandon_DraftAndSent_AbandonedWithBounds()
    {
        var draft = Draft();
        draft
            .CheckTransitionDate(QuoteDate.AddDays(-1), Today)
            .ShouldBe(QuoteTransitionDateError.BeforeQuoteDate);
        draft.Abandon("  Yanlış açıldı. ", QuoteDate, Now);
        draft.Status.ShouldBe(QuoteStatus.Abandoned);
        draft.ClosedDate.ShouldBe(QuoteDate);
        draft.ClosingNote.ShouldBe("Yanlış açıldı.");
        draft.SentDate.ShouldBeNull();
        draft.LossReason.ShouldBeNull();

        var sent = Sent(Today.AddDays(-1));
        sent.CheckTransitionDate(Today.AddDays(-2), Today)
            .ShouldBe(QuoteTransitionDateError.BeforeSentDate);
        sent.Abandon(null, Today, Now);
        sent.Status.ShouldBe(QuoteStatus.Abandoned);
        sent.ClosedDate.ShouldBe(Today);
        sent.ClosingNote.ShouldBeNull();
    }

    [Theory]
    [InlineData("draft-lost")]
    [InlineData("sent-sent")]
    [InlineData("lost-abandoned")]
    [InlineData("lost-lost")]
    [InlineData("abandoned-abandoned")]
    [InlineData("abandoned-sent")]
    public void Transition_NotInTable_ThrowsUnchanged(string pair)
    {
        var quote = pair.Split('-')[0] switch
        {
            "draft" => Draft(),
            "sent" => Sent(Today),
            "lost" => Lost(),
            "abandoned" => Abandoned(),
            _ => throw new ArgumentOutOfRangeException(nameof(pair)),
        };
        var before = (quote.Status, quote.SentDate, quote.ClosedDate, quote.LossReason);

        Action act = pair.Split('-')[1] switch
        {
            "sent" => () => quote.Send(Today, Now.AddMinutes(9)),
            "lost" => () => quote.Lose(LossReason.Price, null, Today, Now.AddMinutes(9)),
            "abandoned" => () => quote.Abandon(null, Today, Now.AddMinutes(9)),
            _ => throw new ArgumentOutOfRangeException(nameof(pair)),
        };

        Should.Throw<InvalidOperationException>(act);
        (quote.Status, quote.SentDate, quote.ClosedDate, quote.LossReason).ShouldBe(before);
    }

    private static Quote Draft() =>
        Quote.Create(
            OrganizationId,
            new QuoteNumber(2026, 1),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            new("Konu", QuoteAmount.Parse("1.000"), QuoteDate, null, null),
            Now
        );

    private static Quote Sent(DateOnly sentDate)
    {
        var quote = Draft();
        quote.Send(sentDate, Now);
        return quote;
    }

    private static Quote Lost()
    {
        var quote = Sent(Today);
        quote.Lose(LossReason.Price, null, Today, Now);
        return quote;
    }

    private static Quote Abandoned()
    {
        var quote = Draft();
        quote.Abandon(null, Today, Now);
        return quote;
    }
}
