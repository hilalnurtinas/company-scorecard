using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.Domain.UnitTests.Quotes;

/// <summary>
/// Spec 0029 — bağlantı (Req 2: 256 bit, yalnız özet, 30 gün), geri alma (Req 3), süre (AC-5) ve olaylar (Req 8:
/// bağlantı ve özeti yok; teklif ve sürüm var; ayrı varlık türü).
/// </summary>
public sealed class QuoteShareLinkTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Org = Guid.CreateVersion7();
    private static readonly Guid Quote = Guid.CreateVersion7();
    private static readonly Guid Actor = Guid.CreateVersion7();

    [Fact]
    public void Create_returns_token_once_and_stores_hash()
    {
        var (link, token) = QuoteShareLink.Create(Org, Quote, 1, Actor, Now);

        // 32 bayt base64url (dolgusuz) = 43 karakter; URL'de güvenli karakterler.
        token.Length.ShouldBe(43);
        token.ShouldMatch("^[A-Za-z0-9_-]+$");
        link.TokenHash.ShouldBe(QuoteShareLink.Hash(token));
        link.TokenHash.ShouldNotContain(token);
        link.TokenHash.Length.ShouldBe(64);
        link.RevisionNo.ShouldBe(1);
        link.QuoteId.ShouldBe(Quote);
        link.CreatedBy.ShouldBe(Actor);
        link.ExpiresAt.ShouldBe(Now.AddDays(30));
        link.StatusAt(Now).ShouldBe(QuoteShareLinkStatus.Active);
    }

    [Fact]
    public void Tokens_are_unique()
    {
        var tokens = Enumerable
            .Range(0, 200)
            .Select(_ => QuoteShareLink.Create(Org, Quote, 0, Actor, Now).Token);

        tokens.Distinct().Count().ShouldBe(200);
    }

    [Fact]
    public void Expires_after_thirty_days()
    {
        var (link, _) = QuoteShareLink.Create(Org, Quote, 0, Actor, Now);

        link.StatusAt(Now.AddDays(30).AddTicks(-1)).ShouldBe(QuoteShareLinkStatus.Active);
        link.StatusAt(Now.AddDays(30)).ShouldBe(QuoteShareLinkStatus.Expired);
    }

    [Fact]
    public void Revoke_is_permanent_and_keeps_first_time()
    {
        var (link, _) = QuoteShareLink.Create(Org, Quote, 0, Actor, Now);

        link.Revoke(Now.AddMinutes(5));
        link.Revoke(Now.AddMinutes(9));

        link.RevokedAt.ShouldBe(Now.AddMinutes(5));
        link.StatusAt(Now.AddMinutes(6)).ShouldBe(QuoteShareLinkStatus.Revoked);
        link.StatusAt(Now.AddDays(40)).ShouldBe(QuoteShareLinkStatus.Revoked);
    }

    [Fact]
    public void Create_rejects_empty_ids_and_negative_revision()
    {
        Should.Throw<ArgumentException>(() =>
            QuoteShareLink.Create(Guid.Empty, Quote, 0, Actor, Now)
        );
        Should.Throw<ArgumentException>(() =>
            QuoteShareLink.Create(Org, Guid.Empty, 0, Actor, Now)
        );
        Should.Throw<ArgumentException>(() =>
            QuoteShareLink.Create(Org, Quote, 0, Guid.Empty, Now)
        );
        Should.Throw<ArgumentOutOfRangeException>(() =>
            QuoteShareLink.Create(Org, Quote, -1, Actor, Now)
        );
    }

    [Theory]
    [InlineData(EventLogType.QuoteShareLinkCreated)]
    [InlineData(EventLogType.QuoteShareLinkRenewed)]
    [InlineData(EventLogType.QuoteShareLinkRevoked)]
    public void Event_carries_quote_and_revision_but_no_token(EventLogType type)
    {
        var (link, token) = QuoteShareLink.Create(Org, Quote, 2, Actor, Now);

        var entry = EventLogEntry.QuoteShareLinkEvent(type, link, Actor, Now);

        entry.Type.ShouldBe(type);
        entry.EntityType.ShouldBe(EventLogEntry.QuoteShareLinkEntityType);
        entry.EntityType.ShouldNotBe(EventLogEntry.QuoteEntityType);
        entry.EntityId.ShouldBe(link.Id);
        entry.RelatedEntityId.ShouldBe(Quote);
        entry.RevisionNo.ShouldBe(2);
        entry.OrganizationId.ShouldBe(Org);
        entry.UserId.ShouldBe(Actor);
        foreach (
            var value in typeof(EventLogEntry)
                .GetProperties()
                .Select(p => p.GetValue(entry)?.ToString())
        )
        {
            (value ?? "").ShouldNotContain(token);
            (value ?? "").ShouldNotContain(link.TokenHash);
        }
    }

    [Fact]
    public void Event_rejects_other_types()
    {
        var (link, _) = QuoteShareLink.Create(Org, Quote, 0, Actor, Now);

        Should.Throw<ArgumentOutOfRangeException>(() =>
            EventLogEntry.QuoteShareLinkEvent(EventLogType.Sent, link, Actor, Now)
        );
    }
}
