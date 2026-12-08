using System.Net;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0007 — AC-12 (KVKK, Req 14; plan R6): kayıp ve vazgeçme açıklamaları geçiş istekleri ve reddedilen
/// istekler sırasında ne uygulama loglarında (her kategori, <c>Trace</c> düzeyi) ne hata yanıtlarında ne de
/// Geçmiş'te geçer.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuoteTransitionPersonalDataLogTests(ApiFactory factory)
{
    [Fact]
    public async Task QuoteTransitionRequests_Notes_NotLogged()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var notes = new List<string>();

        string Note(int n)
        {
            var value = $"Hasta yakını Zebercet Kılınçarslan açıklaması{n} {token}\nikinci satır";
            notes.Add(value);
            return value;
        }

        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var sales = await client.TokenForAsync(factory, factory.TenantASales);
        var finance = await client.TokenForAsync(factory, factory.TenantAFinance);
        var tenantB = await client.TokenForAsync(factory, factory.TenantB);
        var customerId = await client.CreateCustomerIdAsync(owner, $"KVKK Geçiş Müşteri {token}");
        var today = factory.Today();
        var quoteDate = today.AddDays(-3);
        var errorBodies = new List<string>();

        async Task RejectedAsync(Task<HttpResponseMessage> send, HttpStatusCode status)
        {
            using var response = await send;
            response.StatusCode.ShouldBe(status);
            errorBodies.Add(await response.Content.ReadAsStringAsync());
        }

        // 1. Geçerli kayıp ve vazgeçme (açıklamalı).
        var lostQuote = await client.SentAsync(
            owner,
            customerId,
            $"KVKK K {token}",
            quoteDate,
            quoteDate
        );
        _ = await client.TransitionOkAsync(owner, lostQuote, "lost", today, "other", Note(1));
        var abandonQuote = await client.DraftAsync(owner, customerId, $"KVKK V {token}", quoteDate);
        _ = await client.TransitionOkAsync(sales, abandonQuote, "abandoned", today, null, Note(2));

        // 2. Geçersiz alanlar: 501+ karakter açıklama, nedensiz kayıp, ileri tarih.
        var sent = await client.SentAsync(
            owner,
            customerId,
            $"KVKK G {token}",
            quoteDate,
            quoteDate
        );
        var longNote = Note(3) + " " + new string('z', 500);
        notes.Add(longNote);
        foreach (
            var body in new[]
            {
                QuoteTransitionRequests.TransitionBody(
                    "lost",
                    today,
                    sent.Version(),
                    "price",
                    longNote
                ),
                QuoteTransitionRequests.TransitionBody(
                    "lost",
                    today,
                    sent.Version(),
                    null,
                    Note(4)
                ),
                QuoteTransitionRequests.TransitionBody(
                    "lost",
                    today.AddDays(1),
                    sent.Version(),
                    "price",
                    Note(5)
                ),
                QuoteTransitionRequests.TransitionBody(
                    "abandoned",
                    quoteDate.AddDays(-1),
                    sent.Version(),
                    null,
                    Note(6)
                ),
            }
        )
        {
            await RejectedAsync(
                client.TransitionQuoteAsync(owner, sent.Id(), body),
                HttpStatusCode.BadRequest
            );
        }

        // 3. Geçersiz geçiş, eski sürüm, yetkisiz rol, başka kurum.
        await RejectedAsync(
            client.TransitionQuoteAsync(
                owner,
                lostQuote.Id(),
                QuoteTransitionRequests.TransitionBody(
                    "abandoned",
                    today,
                    lostQuote.Version(),
                    null,
                    Note(7)
                )
            ),
            HttpStatusCode.Conflict
        );
        await RejectedAsync(
            client.TransitionQuoteAsync(
                owner,
                sent.Id(),
                QuoteTransitionRequests.TransitionBody(
                    "abandoned",
                    today,
                    sent.Version() + 1,
                    null,
                    Note(8)
                )
            ),
            HttpStatusCode.Conflict
        );
        await RejectedAsync(
            client.TransitionQuoteAsync(
                finance,
                sent.Id(),
                QuoteTransitionRequests.TransitionBody(
                    "lost",
                    today,
                    sent.Version(),
                    "other",
                    Note(9)
                )
            ),
            HttpStatusCode.Forbidden
        );
        await RejectedAsync(
            client.TransitionQuoteAsync(
                tenantB,
                sent.Id(),
                QuoteTransitionRequests.TransitionBody(
                    "lost",
                    today,
                    sent.Version(),
                    "other",
                    Note(10)
                )
            ),
            HttpStatusCode.NotFound
        );

        // Geçmiş açıklamayı göstermez.
        var history = string.Join(
            "\n",
            (await client.HistoryOkAsync(owner, lostQuote.Id()))
                .Concat(await client.HistoryOkAsync(owner, abandonQuote.Id()))
                .Select(e => e.GetRawText())
        );

        var logs = factory.CapturedLogs;
        logs.ShouldContain(
            line => line.Contains("/transitions", StringComparison.Ordinal),
            "log yakalayıcı geçiş isteklerini görmeli"
        );
        errorBodies.Count.ShouldBe(8);
        notes.Count.ShouldBe(11);
        foreach (var value in notes.Distinct(StringComparer.Ordinal))
        {
            logs.ShouldNotContain(
                line => line.Contains(value, StringComparison.OrdinalIgnoreCase),
                "açıklama loga yazılmamalı"
            );
            errorBodies.ShouldNotContain(
                body => body.Contains(value, StringComparison.OrdinalIgnoreCase),
                "açıklama hata yanıtına yazılmamalı"
            );
        }

        foreach (var fragment in new[] { "Kılınçarslan", "Hasta yakını", $"açıklaması1 {token}" })
        {
            logs.ShouldNotContain(line => line.Contains(fragment, StringComparison.Ordinal));
            errorBodies.ShouldNotContain(body => body.Contains(fragment, StringComparison.Ordinal));
            history.ShouldNotContain(fragment);
        }

        // Açıklama yalnız teklifin kapanış bilgisinde durur.
        (await client.GetQuoteOkAsync(owner, lostQuote.Id()))
            .Text("closingNote")
            .ShouldBe(notes[0]);
    }
}
