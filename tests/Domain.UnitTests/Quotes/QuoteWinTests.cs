using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.Domain.UnitTests.Quotes;

/// <summary>
/// Spec 0011 — AC-1 (GÖNDERİLDİ → KAZANILDI, kazanma tarihi saklanır), AC-2 (REVİZYONDA'dan: geçerli
/// sürüm değişmez, taslak "gönderilmedi" kalır), AC-3 (TASLAK, KAYBEDİLDİ, VAZGEÇİLDİ ve KAZANILDI'dan
/// kazanma reddedilir; KAZANILDI'dan geçiş yok) ve AC-4 (bugün ve gönderim tarihi kabul; yarın ve gönderim
/// tarihinden bir gün önce reddedilir).
/// </summary>
public sealed class QuoteWinTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 6);
    private static readonly DateOnly QuoteDate = Today.AddDays(-10);

    [Fact]
    public void Win_Sent_WonWithDateAndUpdatedAt()
    {
        var quote = Sent(Today.AddDays(-3));
        var later = Now.AddMinutes(5);

        quote.Win(Today.AddDays(-1), later);

        quote.Status.ShouldBe(QuoteStatus.Won);
        quote.ClosedDate.ShouldBe(Today.AddDays(-1));
        quote.SentDate.ShouldBe(Today.AddDays(-3));
        quote.LossReason.ShouldBeNull();
        quote.ClosingNote.ShouldBeNull();
        quote.UpdatedAt.ShouldBe(later);
        quote.CurrentRevision.Amount.ShouldBe(1_000m);
        QuoteStatuses.IsOpen(QuoteStatus.Won).ShouldBeFalse();
        QuoteStatuses.Closed.ShouldContain(QuoteStatus.Won);
    }

    [Fact]
    public void Win_Revised_CurrentRevisionKeptDraftUnsent()
    {
        var quote = Sent(Today.AddDays(-4));
        quote.OpenRevision(Today, Now);
        var draft = quote.DraftRevision!;
        quote.UpdateRevision(
            new QuoteContent("Konu", QuoteAmount.Parse("2.500"), QuoteDate, null, null),
            Now
        );

        quote.Win(Today, Now.AddMinutes(1));

        quote.Status.ShouldBe(QuoteStatus.Won);
        quote.ClosedDate.ShouldBe(Today);
        quote.CurrentRevisionNo.ShouldBe(0);
        quote.CurrentRevision.Amount.ShouldBe(1_000m);
        quote.Revisions.Count.ShouldBe(2);
        draft.IsSent.ShouldBeFalse();
        draft.Amount.ShouldBe(2_500m);
        quote.DraftRevision.ShouldBeNull();
        QuoteRevisionStates.Of(quote.Status, draft.SentDate).ShouldBe(QuoteRevisionState.Unsent);
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(-3, null)]
    [InlineData(1, QuoteTransitionDateError.Future)]
    [InlineData(-4, QuoteTransitionDateError.BeforeSentDate)]
    public void Win_DateBounds_TodayAndSentDateAccepted(int offset, QuoteTransitionDateError? error)
    {
        var quote = Sent(Today.AddDays(-3));
        var date = Today.AddDays(offset);

        quote.CheckTransitionDate(date, Today).ShouldBe(error);
        if (error is null)
        {
            quote.Win(date, Now);
            quote.Status.ShouldBe(QuoteStatus.Won);
            quote.ClosedDate.ShouldBe(date);
        }
        else
        {
            Should.Throw<ArgumentOutOfRangeException>(() => quote.Win(date, Now.AddMinutes(1)));
            quote.Status.ShouldBe(QuoteStatus.Sent);
            quote.ClosedDate.ShouldBeNull();
            quote.UpdatedAt.ShouldBe(Now);
        }
    }

    [Fact]
    public void Win_Revised_LowerBoundIsLastSentRevisionDate()
    {
        var quote = Sent(Today.AddDays(-8));
        quote.OpenRevision(Today, Now);
        quote.SendRevision(Today.AddDays(-2), Now);
        quote.OpenRevision(Today, Now);

        quote
            .CheckTransitionDate(Today.AddDays(-3), Today)
            .ShouldBe(QuoteTransitionDateError.BeforeSentDate);
        Should.Throw<ArgumentOutOfRangeException>(() => quote.Win(Today.AddDays(-3), Now));
        quote.Status.ShouldBe(QuoteStatus.Revised);

        quote.Win(Today.AddDays(-2), Now);
        quote.Status.ShouldBe(QuoteStatus.Won);
        quote.CurrentRevisionNo.ShouldBe(1);
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("lost")]
    [InlineData("abandoned")]
    [InlineData("won")]
    public void Win_FromNonWinnableStatus_ThrowsUnchanged(string status)
    {
        var quote = status switch
        {
            "draft" => Draft(),
            "lost" => Closed(q => q.Lose(LossReason.Price, null, Today, Now)),
            "abandoned" => Closed(q => q.Abandon(null, Today, Now)),
            "won" => Closed(q => q.Win(Today, Now)),
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };
        var before = (quote.Status, quote.ClosedDate, quote.UpdatedAt, quote.LossReason);

        Should.Throw<InvalidOperationException>(() => quote.Win(Today, Now.AddMinutes(9)));

        (quote.Status, quote.ClosedDate, quote.UpdatedAt, quote.LossReason).ShouldBe(before);
    }

    [Fact]
    public void Won_NoOutgoingTransition()
    {
        QuoteTransition.All.ShouldNotContain(t => t.From == QuoteStatus.Won);
        var quote = Closed(q => q.Win(Today, Now));

        Should.Throw<InvalidOperationException>(() => quote.Send(Today, Now));
        Should.Throw<InvalidOperationException>(() => quote.OpenRevision(Today, Now));
        Should.Throw<InvalidOperationException>(() =>
            quote.Lose(LossReason.Price, null, Today, Now)
        );
        Should.Throw<InvalidOperationException>(() => quote.Abandon(null, Today, Now));
        quote.Status.ShouldBe(QuoteStatus.Won);
    }

    private static Quote Draft() =>
        Quote.Create(
            Guid.CreateVersion7(),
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

    private static Quote Closed(Action<Quote> close)
    {
        var quote = Sent(Today);
        close(quote);
        return quote;
    }
}
