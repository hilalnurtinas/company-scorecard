using System.Net;
using System.Text.Json;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0007 — AC-1 (gönder, tarih kuralları, gönderilmiş teklif düzenlenemez), AC-2 (kaybedildi), AC-3
/// (vazgeçildi), AC-4 (geçersiz geçişler), AC-5 (eşzamanlılık).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuoteTransitionTests(ApiFactory factory)
{
    [Fact]
    public async Task SendQuote_Draft_SentWithDate()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var today = factory.Today();

        foreach (var user in new[] { factory.TenantA, factory.TenantASales })
        {
            var session = await client.TokenForAsync(factory, user);
            var customerId = await client.CreateCustomerIdAsync(
                session,
                $"Gönder Müşteri {user.Role} {token}"
            );
            var draft = await client.DraftAsync(
                session,
                customerId,
                $"Gönder {user.Role} {token}",
                today.AddDays(-3)
            );
            var other = await client.DraftAsync(
                session,
                customerId,
                $"Diğer {user.Role} {token}",
                today
            );
            factory.Clock.Advance(TimeSpan.FromSeconds(1));

            var sent = await client.TransitionOkAsync(session, draft, "sent", today);

            var stored = await client.GetQuoteOkAsync(session, draft.Id());
            foreach (var quote in new[] { sent, stored })
            {
                quote.Text("status").ShouldBe("sent");
                quote.Text("sentDate").ShouldBe(today.Iso());
                quote.GetProperty("ageDays").GetInt32().ShouldBe(0);
                quote.Has("closedDate").ShouldBeFalse();
                quote.Has("lossReason").ShouldBeFalse();
                quote.Number().ShouldBe(draft.Number());
                quote.Text("revision").ShouldBe("R0");
                quote.Text("amount").ShouldBe(draft.Text("amount"));
                quote.Text("subject").ShouldBe(draft.Text("subject"));
            }

            sent.Version().ShouldNotBe(draft.Version());
            stored.GetRawText().ShouldBe(sent.GetRawText());
            sent.GetProperty("updatedAt").GetDateTimeOffset().ShouldBe(factory.Clock.GetUtcNow());

            // Geçişten sonra teklif son değişiklik sırasında başa gelir.
            (await client.ListQuotesOkAsync(session, customerId: customerId))
                .Ids()
                .ShouldBe([draft.Id(), other.Id()]);
        }
    }

    [Fact]
    public async Task SendQuote_DateRules_RejectedAndAccepted()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Tarih Müşteri {token}");
        var today = factory.Today();
        var quoteDate = today.AddDays(-5);
        var draft = await client.DraftAsync(owner, customerId, $"Tarih {token}", quoteDate);

        foreach (
            var (date, message) in new[]
            {
                (today.AddDays(1), "Gönderim tarihi bugünden ileri olamaz."),
                (quoteDate.AddDays(-1), "Gönderim tarihi teklif tarihinden önce olamaz."),
            }
        )
        {
            using var response = await client.TransitionQuoteAsync(
                owner,
                draft.Id(),
                QuoteTransitionRequests.TransitionBody("sent", date, draft.Version())
            );
            var problem = await response.ShouldBeProblemAsync(
                HttpStatusCode.BadRequest,
                "request.validation_failed"
            );
            problem.FieldErrors().ShouldBe(new[] { ("date", message) });
            (await client.GetQuoteOkAsync(owner, draft.Id()))
                .GetRawText()
                .ShouldBe(draft.GetRawText());
        }

        (await client.HistoryOkAsync(owner, draft.Id())).Length.ShouldBe(1);

        // Sınırlar: teklif tarihi ve bugün kabul edilir.
        var atQuoteDate = await client.TransitionOkAsync(owner, draft, "sent", quoteDate);
        atQuoteDate.Text("sentDate").ShouldBe(quoteDate.Iso());
        atQuoteDate.GetProperty("ageDays").GetInt32().ShouldBe(5);
        var second = await client.DraftAsync(owner, customerId, $"Bugün {token}", quoteDate);
        (await client.TransitionOkAsync(owner, second, "sent", today))
            .Text("sentDate")
            .ShouldBe(today.Iso());
    }

    [Fact]
    public async Task UpdateQuote_NotDraft_RejectedUnchanged()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var sales = await client.TokenForAsync(factory, factory.TenantASales);
        var customerId = await client.CreateCustomerIdAsync(sales, $"Donuk Müşteri {token}");
        var today = factory.Today();
        var quoteDate = today.AddDays(-4);

        var sent = await client.SentAsync(sales, customerId, $"Donuk G {token}", quoteDate, today);
        var lost = await client.TransitionOkAsync(
            sales,
            await client.SentAsync(sales, customerId, $"Donuk K {token}", quoteDate, today),
            "lost",
            today,
            "timing"
        );
        var abandoned = await client.TransitionOkAsync(
            sales,
            await client.DraftAsync(sales, customerId, $"Donuk V {token}", quoteDate),
            "abandoned",
            today
        );

        foreach (var quote in new[] { sent, lost, abandoned })
        {
            foreach (
                var change in new[]
                {
                    QuoteRequests.UpdateBodyFrom(quote).With("amount", "9.999,99"),
                    QuoteRequests.UpdateBodyFrom(quote).With("subject", $"Değişti {token}"),
                    QuoteRequests.UpdateBodyFrom(quote).With("assigneeId", factory.TenantA.UserId),
                    QuoteRequests.UpdateBodyFrom(quote),
                }
            )
            {
                using var response = await client.UpdateQuoteAsync(sales, quote.Id(), change);
                var problem = await response.ShouldBeProblemAsync(
                    HttpStatusCode.Conflict,
                    "quote.not_editable"
                );
                problem
                    .Text("title")
                    .ShouldBe("Bu teklif gönderildiği ya da kapatıldığı için düzenlenemez.");
            }

            (await client.GetQuoteOkAsync(sales, quote.Id()))
                .GetRawText()
                .ShouldBe(quote.GetRawText());
        }

        // Taslakken açılmış eski sürümle düzenleme: çakışma (teklif bu arada gönderildi).
        var draft = await client.DraftAsync(sales, customerId, $"Donuk E {token}", quoteDate);
        var afterSend = await client.TransitionOkAsync(sales, draft, "sent", today);
        using var stale = await client.UpdateQuoteAsync(
            sales,
            draft.Id(),
            QuoteRequests.UpdateBodyFrom(draft).With("amount", "1,00")
        );
        await stale.ShouldBeProblemAsync(HttpStatusCode.Conflict, "quote.concurrency_conflict");
        (await client.GetQuoteOkAsync(sales, draft.Id()))
            .GetRawText()
            .ShouldBe(afterSend.GetRawText());
    }

    [Fact]
    public async Task LoseQuote_WithReason_Lost()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Kayıp Müşteri {token}");
        var today = factory.Today();
        var sentDate = today.AddDays(-6);
        var note500 = new string('a', 495) + token[..5];

        foreach (
            var (reason, note, closed, expectedNote) in new (string, string?, DateOnly, string?)[]
            {
                ("price", null, sentDate, null),
                ("competitor", note500, today, note500),
                ("timing", "  Bütçe ertelendi.  ", today.AddDays(-1), "Bütçe ertelendi."),
                ("other", "Proje iptal edildi.", today, "Proje iptal edildi."),
            }
        )
        {
            var sent = await client.SentAsync(
                owner,
                customerId,
                $"Kayıp {reason} {token}",
                sentDate,
                sentDate
            );
            var lost = await client.TransitionOkAsync(owner, sent, "lost", closed, reason, note);
            var stored = await client.GetQuoteOkAsync(owner, sent.Id());
            stored.GetRawText().ShouldBe(lost.GetRawText());
            lost.Text("status").ShouldBe("lost");
            lost.Text("lossReason").ShouldBe(reason);
            lost.OptionalString("closingNote").ShouldBe(expectedNote);
            lost.Text("closedDate").ShouldBe(closed.Iso());
            lost.Text("sentDate").ShouldBe(sentDate.Iso());
            lost.Has("ageDays").ShouldBeFalse();
            lost.Version().ShouldNotBe(sent.Version());
        }
    }

    [Theory]
    [InlineData("no-reason", "lossReason", "Kayıp nedenini seçin.")]
    [InlineData("unknown-reason", "lossReason", "Kayıp nedenini seçin.")]
    [InlineData("other-no-note", "note", "Açıklama zorunludur.")]
    [InlineData("other-blank-note", "note", "Açıklama zorunludur.")]
    [InlineData("note-501", "note", "Açıklama en çok 500 karakter olabilir.")]
    [InlineData("before-sent", "date", "Kapanış tarihi gönderim tarihinden önce olamaz.")]
    [InlineData("tomorrow", "date", "Kapanış tarihi bugünden ileri olamaz.")]
    public async Task LoseQuote_InvalidInput_Rejected(string input, string field, string message)
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Geçersiz Müşteri {token}");
        var today = factory.Today();
        var sentDate = today.AddDays(-2);
        var sent = await client.SentAsync(
            owner,
            customerId,
            $"Geçersiz {token}",
            sentDate,
            sentDate
        );

        var (reason, note, date) = input switch
        {
            "no-reason" => ((string?)null, (string?)null, today),
            "unknown-reason" => ("cheap", null, today),
            "other-no-note" => ("other", null, today),
            "other-blank-note" => ("other", "   ", today),
            "note-501" => ("price", new string('a', 501), today),
            "before-sent" => ("price", null, sentDate.AddDays(-1)),
            "tomorrow" => ("price", null, today.AddDays(1)),
            _ => throw new ArgumentOutOfRangeException(nameof(input)),
        };

        using var response = await client.TransitionQuoteAsync(
            owner,
            sent.Id(),
            QuoteTransitionRequests.TransitionBody("lost", date, sent.Version(), reason, note)
        );
        var problem = await response.ShouldBeProblemAsync(
            HttpStatusCode.BadRequest,
            "request.validation_failed"
        );
        problem.FieldErrors().ShouldBe(new[] { (field, message) });
        (await client.GetQuoteOkAsync(owner, sent.Id())).GetRawText().ShouldBe(sent.GetRawText());
        (await factory.EventsAsync(factory.TenantA, sent.Id())).Count.ShouldBe(2);
    }

    [Fact]
    public async Task AbandonQuote_DraftAndSent_Abandoned()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var sales = await client.TokenForAsync(factory, factory.TenantASales);
        var customerId = await client.CreateCustomerIdAsync(sales, $"Vazgeç Müşteri {token}");
        var today = factory.Today();
        var quoteDate = today.AddDays(-8);

        // TASLAK → VAZGEÇİLDİ: alt sınır teklif tarihi; kayıp nedeni gönderilse de saklanmaz.
        var draft = await client.DraftAsync(sales, customerId, $"Vazgeç T {token}", quoteDate);
        var fromDraft = await client.TransitionOkAsync(
            sales,
            draft,
            "abandoned",
            quoteDate,
            "price",
            "  Yanlış açıldı.  "
        );
        fromDraft.Text("status").ShouldBe("abandoned");
        fromDraft.Text("closedDate").ShouldBe(quoteDate.Iso());
        fromDraft.Text("closingNote").ShouldBe("Yanlış açıldı.");
        fromDraft.Has("sentDate").ShouldBeFalse();
        fromDraft.Has("lossReason").ShouldBeFalse();
        fromDraft.Has("ageDays").ShouldBeFalse();
        (await client.GetQuoteOkAsync(sales, draft.Id()))
            .GetRawText()
            .ShouldBe(fromDraft.GetRawText());

        // GÖNDERİLDİ → VAZGEÇİLDİ: alt sınır gönderim tarihi; açıklama isteğe bağlı.
        var sentDate = today.AddDays(-3);
        var sent = await client.SentAsync(
            sales,
            customerId,
            $"Vazgeç G {token}",
            quoteDate,
            sentDate
        );
        var fromSent = await client.TransitionOkAsync(sales, sent, "abandoned", sentDate);
        fromSent.Text("status").ShouldBe("abandoned");
        fromSent.Text("closedDate").ShouldBe(sentDate.Iso());
        fromSent.Text("sentDate").ShouldBe(sentDate.Iso());
        fromSent.Has("closingNote").ShouldBeFalse();
        fromSent.Has("lossReason").ShouldBeFalse();
        (await client.GetQuoteOkAsync(sales, sent.Id()))
            .GetRawText()
            .ShouldBe(fromSent.GetRawText());
    }

    [Fact]
    public async Task AbandonQuote_DateRules_Rejected()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Vazgeç Tarih {token}");
        var today = factory.Today();
        var quoteDate = today.AddDays(-5);
        var draft = await client.DraftAsync(owner, customerId, $"VT T {token}", quoteDate);
        var sent = await client.SentAsync(
            owner,
            customerId,
            $"VT G {token}",
            quoteDate,
            today.AddDays(-2)
        );

        foreach (
            var (quote, date, message) in new (JsonElement, DateOnly, string)[]
            {
                (draft, quoteDate.AddDays(-1), "Kapanış tarihi teklif tarihinden önce olamaz."),
                (draft, today.AddDays(1), "Kapanış tarihi bugünden ileri olamaz."),
                (sent, today.AddDays(-3), "Kapanış tarihi gönderim tarihinden önce olamaz."),
                (sent, today.AddDays(1), "Kapanış tarihi bugünden ileri olamaz."),
            }
        )
        {
            using var response = await client.TransitionQuoteAsync(
                owner,
                quote.Id(),
                QuoteTransitionRequests.TransitionBody("abandoned", date, quote.Version())
            );
            var problem = await response.ShouldBeProblemAsync(
                HttpStatusCode.BadRequest,
                "request.validation_failed"
            );
            problem.FieldErrors().ShouldBe(new[] { ("date", message) });
            (await client.GetQuoteOkAsync(owner, quote.Id()))
                .GetRawText()
                .ShouldBe(quote.GetRawText());
        }

        (await factory.EventsAsync(factory.TenantA, draft.Id())).Count.ShouldBe(1);
        (await factory.EventsAsync(factory.TenantA, sent.Id())).Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("draft", "lost")]
    [InlineData("draft", "draft")]
    [InlineData("draft", "revised")]
    [InlineData("draft", "won")]
    [InlineData("draft", "")]
    [InlineData("draft", "Sent")]
    [InlineData("sent", "sent")]
    [InlineData("sent", "draft")]
    [InlineData("sent", "revised")]
    [InlineData("sent", "won")]
    [InlineData("lost", "sent")]
    [InlineData("lost", "lost")]
    [InlineData("lost", "abandoned")]
    [InlineData("lost", "won")]
    [InlineData("abandoned", "sent")]
    [InlineData("abandoned", "lost")]
    [InlineData("abandoned", "abandoned")]
    [InlineData("abandoned", "revised")]
    public async Task TransitionQuote_Invalid_RejectedNothingWritten(string from, string target)
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Geçersiz G {token}");
        var today = factory.Today();
        var quoteDate = today.AddDays(-3);
        var quote = from switch
        {
            "draft" => await client.DraftAsync(owner, customerId, $"GG {token}", quoteDate),
            "sent" => await client.SentAsync(owner, customerId, $"GG {token}", quoteDate, today),
            "lost" => await client.TransitionOkAsync(
                owner,
                await client.SentAsync(owner, customerId, $"GG {token}", quoteDate, quoteDate),
                "lost",
                today,
                "price"
            ),
            "abandoned" => await client.TransitionOkAsync(
                owner,
                await client.DraftAsync(owner, customerId, $"GG {token}", quoteDate),
                "abandoned",
                today
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(from)),
        };
        var eventsBefore = await factory.EventCountAsync(factory.TenantA);

        using var response = await client.TransitionQuoteAsync(
            owner,
            quote.Id(),
            QuoteTransitionRequests.TransitionBody(
                target,
                today,
                quote.Version(),
                "price",
                "Geçersiz geçiş notu"
            )
        );

        var problem = await response.ShouldBeProblemAsync(
            HttpStatusCode.Conflict,
            "quote.invalid_transition"
        );
        problem.Text("title").ShouldBe("Bu teklifin durumu bu şekilde değiştirilemez.");
        (await client.GetQuoteOkAsync(owner, quote.Id())).GetRawText().ShouldBe(quote.GetRawText());
        (await factory.EventCountAsync(factory.TenantA)).ShouldBe(eventsBefore);
    }

    [Fact]
    public async Task TransitionQuote_Concurrent_OneAppliedOneEvent()
    {
        var token = CustomerRequests.NewToken();
        using var setup = factory.CreateClient();
        var owner = await setup.TokenForAsync(factory, factory.TenantA);
        var sales = await setup.TokenForAsync(factory, factory.TenantASales);
        var customerId = await setup.CreateCustomerIdAsync(owner, $"Yarış Müşteri {token}");
        var today = factory.Today();

        for (var round = 0; round < 6; round++)
        {
            var draft = await setup.DraftAsync(
                owner,
                customerId,
                $"Yarış {round} {token}",
                today.AddDays(-1)
            );
            using var first = factory.CreateClient();
            using var second = factory.CreateClient();

            // Çift turlar: iki geçiş; tek turlar: geçiş + düzenleme. Aynı açılmış sürümle.
            var sendTask = first.TransitionQuoteAsync(
                owner,
                draft.Id(),
                QuoteTransitionRequests.TransitionBody("sent", today, draft.Version())
            );
            var otherTask =
                round % 2 == 0
                    ? second.TransitionQuoteAsync(
                        sales,
                        draft.Id(),
                        QuoteTransitionRequests.TransitionBody("abandoned", today, draft.Version())
                    )
                    : second.UpdateQuoteAsync(
                        sales,
                        draft.Id(),
                        QuoteRequests.UpdateBodyFrom(draft).With("amount", "7,77")
                    );
            var responses = await Task.WhenAll(sendTask, otherTask);

            responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
            var loser = responses.Single(r => r.StatusCode != HttpStatusCode.OK);
            await loser.ShouldBeProblemAsync(HttpStatusCode.Conflict, "quote.concurrency_conflict");
            var winner = await responses
                .Single(r => r.StatusCode == HttpStatusCode.OK)
                .ReadElementAsync();
            foreach (var response in responses)
            {
                response.Dispose();
            }

            var stored = await setup.GetQuoteOkAsync(owner, draft.Id());
            stored.GetRawText().ShouldBe(winner.GetRawText());
            var events = await factory.EventsAsync(factory.TenantA, draft.Id());
            var winnerIsTransition = stored.Text("status") != "draft";
            events.Count.ShouldBe(winnerIsTransition ? 2 : 1);
            events[0].ToStatus.ShouldBe(QuoteStatus.Draft);
            if (winnerIsTransition)
            {
                events[1]
                    .ToStatus.ShouldBe(
                        stored.Text("status") == "sent" ? QuoteStatus.Sent : QuoteStatus.Abandoned
                    );
            }
            else
            {
                stored.Text("amount").ShouldBe("7.77");
            }
        }
    }
}
