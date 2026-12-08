using System.Net;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0008 — AC-12: Finans ve Görüntüleyici revizyon açamaz, düzenleyemez, gönderemez (rol × işlem);
/// A kurumu B'nin teklifinde revizyon yapamaz ve sürümlerini göremez ("bulunamadı" ile aynı); sürüm konusu
/// ve notu loglarda ve hata yanıtlarında bulunmaz (KVKK, plan R8).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuoteRevisionAccessTests(ApiFactory factory)
{
    [Theory]
    [InlineData("finance", "open")]
    [InlineData("finance", "edit")]
    [InlineData("finance", "send")]
    [InlineData("viewer", "open")]
    [InlineData("viewer", "edit")]
    [InlineData("viewer", "send")]
    public async Task Revision_FinanceAndViewer_Forbidden(string role, string action)
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Revizyon Rol {token}");
        var today = factory.Today();
        var quote =
            action == "open"
                ? await client.SentAsync(
                    owner,
                    customerId,
                    $"Revizyon Rol {token}",
                    today.AddDays(-1),
                    today.AddDays(-1)
                )
                : await client.RevisedAsync(
                    owner,
                    customerId,
                    $"Revizyon Rol {token}",
                    today.AddDays(-1),
                    today
                );
        var user = role == "finance" ? factory.TenantAFinance : factory.TenantAViewer;
        var session = await client.TokenForAsync(factory, user);
        var rowsBefore = await factory.RevisionRowsAsync(factory.TenantA, quote.Id());
        var eventsBefore = await factory.EventCountAsync(factory.TenantA);

        using var response = action switch
        {
            "open" => await client.TransitionQuoteAsync(
                session,
                quote.Id(),
                QuoteTransitionRequests.TransitionBody(
                    QuoteRevisionRequests.Revised,
                    today,
                    quote.Version()
                )
            ),
            "edit" => await client.UpdateQuoteAsync(
                session,
                quote.Id(),
                QuoteRevisionRequests.RevisionBody(quote, "Yetkisiz", "9")
            ),
            _ => await client.TransitionQuoteAsync(
                session,
                quote.Id(),
                QuoteTransitionRequests.TransitionBody("sent", today, quote.Version())
            ),
        };

        await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
        (await client.GetQuoteOkAsync(owner, quote.Id())).GetRawText().ShouldBe(quote.GetRawText());
        (await factory.RevisionRowsAsync(factory.TenantA, quote.Id()))
            .Snapshot()
            .ShouldBe(rowsBefore.Snapshot());
        (await factory.EventCountAsync(factory.TenantA)).ShouldBe(eventsBefore);

        // Bu roller sürümleri ve geçmişi okur.
        (await client.RevisionsOkAsync(session, quote.Id())).Length.ShouldBe(rowsBefore.Count);
        (await client.RevisionOkAsync(session, quote.Id(), 0)).Text("state").ShouldBe("sent");
        (await client.HistoryOkAsync(session, quote.Id())).Length.ShouldBeGreaterThan(1);
    }

    [Fact]
    public async Task Revisions_OtherTenant_NotFound()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenantB = await client.TokenForAsync(factory, factory.TenantB);
        var bCustomer = await client.CreateCustomerIdAsync(tenantB, $"Gizli B Revize {token}");
        var today = factory.Today();
        var bSent = await client.SentAsync(
            tenantB,
            bCustomer,
            $"Gizli B gönderilen {token}",
            today,
            today
        );
        var bRevised = await client.RevisedAsync(
            tenantB,
            bCustomer,
            $"Gizli B revize {token}",
            today,
            today
        );
        var bRows = (await factory.RevisionRowsAsync(factory.TenantB, bSent.Id()))
            .Concat(await factory.RevisionRowsAsync(factory.TenantB, bRevised.Id()))
            .Snapshot();
        var bEvents = await factory.EventCountAsync(factory.TenantB);
        var tenantA = await client.TokenForAsync(factory, factory.TenantA);
        var randomId = Guid.CreateVersion7();
        var notFound = await (
            await client.GetRevisionsAsync(tenantA, randomId)
        ).NotFoundBodyAsync();

        // Revizyon açma, taslak düzenleme, gönderme, kapama.
        foreach (
            var (quote, target) in new[]
            {
                (bSent, QuoteRevisionRequests.Revised),
                (bRevised, "sent"),
                (bRevised, "abandoned"),
                (bRevised, QuoteRevisionRequests.Revised),
            }
        )
        {
            (
                await (
                    await client.TransitionQuoteAsync(
                        tenantA,
                        quote.Id(),
                        QuoteTransitionRequests.TransitionBody(target, today, quote.Version())
                    )
                ).NotFoundBodyAsync()
            ).ShouldBe(notFound);
        }

        (
            await (
                await client.UpdateQuoteAsync(
                    tenantA,
                    bRevised.Id(),
                    QuoteRevisionRequests.RevisionBody(bRevised, "A'dan", "1")
                )
            ).NotFoundBodyAsync()
        ).ShouldBe(notFound);

        // Sürümler ve tek sürüm görünmez.
        foreach (var quote in new[] { bSent, bRevised })
        {
            (
                await (await client.GetRevisionsAsync(tenantA, quote.Id())).NotFoundBodyAsync()
            ).ShouldBe(notFound);
            foreach (var no in new[] { 0, 1 })
            {
                (
                    await (
                        await client.GetRevisionAsync(tenantA, quote.Id(), no)
                    ).NotFoundBodyAsync()
                ).ShouldBe(notFound);
            }
        }

        (await client.ListByStatusOkAsync(tenantA, "open", search: token)).Total().ShouldBe(0);

        // B'nin verisi değişmedi.
        (await client.GetQuoteOkAsync(tenantB, bSent.Id()))
            .GetRawText()
            .ShouldBe(bSent.GetRawText());
        (await client.GetQuoteOkAsync(tenantB, bRevised.Id()))
            .GetRawText()
            .ShouldBe(bRevised.GetRawText());
        (await factory.RevisionRowsAsync(factory.TenantB, bSent.Id()))
            .Concat(await factory.RevisionRowsAsync(factory.TenantB, bRevised.Id()))
            .Snapshot()
            .ShouldBe(bRows);
        (await factory.EventCountAsync(factory.TenantB)).ShouldBe(bEvents);
        (await client.RevisionsOkAsync(tenantB, bRevised.Id())).Length.ShouldBe(2);
    }

    [Fact]
    public async Task RevisionRequests_SubjectAndNote_NotLogged()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var secrets = new List<string>();

        string Secret(string kind, int n)
        {
            var value = $"Hasta yakını Zebercet Kılınçarslan {kind}{n} {token}";
            secrets.Add(value);
            return value;
        }

        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var finance = await client.TokenForAsync(factory, factory.TenantAFinance);
        var tenantB = await client.TokenForAsync(factory, factory.TenantB);
        var customerId = await client.CreateCustomerIdAsync(owner, $"KVKK Revizyon {token}");
        var otherCustomer = await client.CreateCustomerIdAsync(owner, $"KVKK Başka {token}");
        var today = factory.Today();
        var errorBodies = new List<string>();

        async Task RejectedAsync(Task<HttpResponseMessage> send, HttpStatusCode status)
        {
            using var response = await send;
            response.StatusCode.ShouldBe(status);
            errorBodies.Add(await response.Content.ReadAsStringAsync());
        }

        // 1. Geçerli revizyon: aç, konu ve notla kaydet, gönder, yeniden aç.
        var revised = await client.RevisedAsync(
            owner,
            customerId,
            Secret("konu", 0),
            today.AddDays(-2),
            today
        );
        revised = await client.UpdateRevisionOkAsync(
            owner,
            revised,
            Secret("konu", 1),
            "10",
            null,
            Secret("not", 1) + "\nikinci satır"
        );
        var sent = await client.SendRevisionOkAsync(owner, revised, today);
        var r2 = await client.OpenRevisionOkAsync(owner, sent, today);

        // 2. Reddedilen düzenlemeler: uzun konu, uzun not, teklif alanı, eski sürüm, yetkisiz, başka kurum.
        var longSubject = Secret("konu", 2) + new string('z', 200);
        var longNote = Secret("not", 3) + new string('z', 2000);
        await RejectedAsync(
            client.UpdateQuoteAsync(
                owner,
                r2.Id(),
                QuoteRevisionRequests.RevisionBody(r2, longSubject, "1")
            ),
            HttpStatusCode.BadRequest
        );
        await RejectedAsync(
            client.UpdateQuoteAsync(
                owner,
                r2.Id(),
                QuoteRevisionRequests.RevisionBody(r2, "Konu", "1", null, longNote)
            ),
            HttpStatusCode.BadRequest
        );
        await RejectedAsync(
            client.UpdateQuoteAsync(
                owner,
                r2.Id(),
                QuoteRevisionRequests
                    .RevisionBody(r2, Secret("konu", 4), "1", null, Secret("not", 4))
                    .With("customerId", otherCustomer)
            ),
            HttpStatusCode.BadRequest
        );
        await RejectedAsync(
            client.UpdateQuoteAsync(
                owner,
                r2.Id(),
                QuoteRevisionRequests
                    .RevisionBody(r2, Secret("konu", 5), "1", null, Secret("not", 5))
                    .With("version", r2.Version() + 1)
            ),
            HttpStatusCode.Conflict
        );
        await RejectedAsync(
            client.UpdateQuoteAsync(
                finance,
                r2.Id(),
                QuoteRevisionRequests.RevisionBody(
                    r2,
                    Secret("konu", 6),
                    "1",
                    null,
                    Secret("not", 6)
                )
            ),
            HttpStatusCode.Forbidden
        );
        await RejectedAsync(
            client.UpdateQuoteAsync(
                tenantB,
                r2.Id(),
                QuoteRevisionRequests.RevisionBody(
                    r2,
                    Secret("konu", 7),
                    "1",
                    null,
                    Secret("not", 7)
                )
            ),
            HttpStatusCode.NotFound
        );
        await RejectedAsync(
            client.UpdateQuoteAsync(
                owner,
                sent.Id(),
                QuoteRevisionRequests.RevisionBody(
                    sent,
                    Secret("konu", 8),
                    "1",
                    null,
                    Secret("not", 8)
                )
            ),
            HttpStatusCode.Conflict
        );

        // 3. Reddedilen geçişler ve başka kurumun sürüm okuması.
        await RejectedAsync(
            client.TransitionQuoteAsync(
                owner,
                r2.Id(),
                QuoteTransitionRequests.TransitionBody("sent", today.AddDays(1), r2.Version())
            ),
            HttpStatusCode.BadRequest
        );
        await RejectedAsync(
            client.TransitionQuoteAsync(
                owner,
                r2.Id(),
                QuoteTransitionRequests.TransitionBody(
                    QuoteRevisionRequests.Revised,
                    today,
                    r2.Version()
                )
            ),
            HttpStatusCode.Conflict
        );
        await RejectedAsync(client.GetRevisionsAsync(tenantB, r2.Id()), HttpStatusCode.NotFound);
        await RejectedAsync(client.GetRevisionAsync(tenantB, r2.Id(), 1), HttpStatusCode.NotFound);

        // Sürümler yetkili okumada görünür (panel), Geçmiş'te değil.
        var history = string.Join(
            "\n",
            (await client.HistoryOkAsync(owner, r2.Id())).Select(e => e.GetRawText())
        );
        (await client.RevisionOkAsync(owner, r2.Id(), 1)).Text("subject").ShouldBe(secrets[1]);

        var logs = factory.CapturedLogs;
        logs.ShouldContain(
            line => line.Contains("/transitions", StringComparison.Ordinal),
            "log yakalayıcı istekleri görmeli"
        );
        errorBodies.Count.ShouldBe(11);
        foreach (var value in secrets.Distinct(StringComparer.Ordinal))
        {
            logs.ShouldNotContain(
                line => line.Contains(value, StringComparison.OrdinalIgnoreCase),
                "sürüm konusu/notu loga yazılmamalı"
            );
            errorBodies.ShouldNotContain(
                body => body.Contains(value, StringComparison.OrdinalIgnoreCase),
                "sürüm konusu/notu hata yanıtına yazılmamalı"
            );
        }

        foreach (var fragment in new[] { "Kılınçarslan", "Hasta yakını", "ikinci satır" })
        {
            logs.ShouldNotContain(line => line.Contains(fragment, StringComparison.Ordinal));
            errorBodies.ShouldNotContain(body => body.Contains(fragment, StringComparison.Ordinal));
            history.ShouldNotContain(fragment);
        }
    }
}
