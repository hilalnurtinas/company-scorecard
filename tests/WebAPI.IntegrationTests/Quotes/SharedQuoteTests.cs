using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using UglyToad.PdfPig;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0029 — müşteri sayfası (oturumsuz): AC-3 (bağlı sürümün alanları; iletişim, sorumlu, durum yok; PDF), AC-5
/// (yok, süresi dolmuş, geri alınmış, yenilenmiş: aynı yanıt), AC-6 (güncellendi, kapalı; ayrıntı yok), AC-7
/// (bağlantı yalnız kendi teklifini açar), AC-8 (loglarda bağlantı ve içerik yok; açılış hiçbir şey yazmaz), AC-10.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class SharedQuoteTests(ApiFactory factory)
{
    private const string ViewPath = "/api/shared-quotes/view";
    private const string PdfPath = "/api/shared-quotes/pdf";

    internal static Task<HttpResponseMessage> ViewAsync(HttpClient client, string? token) =>
        client.PostAsJsonAsync(ViewPath, new { token });

    private static Task<HttpResponseMessage> PdfAsync(HttpClient client, string? token) =>
        client.PostAsJsonAsync(PdfPath, new { token });

    private static async Task<JsonElement> ViewOkAsync(HttpClient client, string token)
    {
        using var response = await ViewAsync(client, token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    private async Task<(
        HttpClient Client,
        TestTenant Owner,
        string Session,
        Guid Customer,
        DateOnly Today
    )> TenantAsync(string name)
    {
        var client = factory.CreateClient();
        var owner = await factory.AddTenantAsync(
            $"{name} {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        var session = await client.TokenForAsync(factory, owner);
        var customer = (
            await client.CreateCustomerOkAsync(
                session,
                new
                {
                    title = "Çağrı Işıklı İnşaat Ürün Şti.",
                    contactName = "Gülşen Işık",
                    email = "gulsen@cagri-insaat.example",
                    phone = "+90 532 555 01 02",
                }
            )
        ).Id();
        return (client, owner, session, customer, factory.Today());
    }

    private static string Date(DateOnly date) =>
        date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task Valid_link_shows_bound_revision_without_contact_assignee_status()
    {
        var (client, owner, session, customer, today) = await TenantAsync("Müşteri Sayfa");
        using var disposeClient = client;
        var draft = await client.CreateQuoteOkAsync(
            session,
            QuoteRequests
                .RequiredBody(customer, "Güneş paneli", "1.250.000,50")
                .With("quoteDate", today.AddDays(-2).Iso())
                .With("validUntil", today.AddDays(20).Iso())
                .With("note", "Montaj dahil.")
        );
        var sent = await client.TransitionOkAsync(session, draft, "sent", today);
        var token = (await QuoteShareLinkTests.CreateLinkOkAsync(client, session, sent.Id())).Text(
            "token"
        );
        var anonymous = factory.CreateClient();

        using var response = await ViewAsync(anonymous, token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var raw = await response.Content.ReadAsStringAsync();
        var body = JsonDocument.Parse(raw).RootElement;
        body.Text("state").ShouldBe("open");
        body.Text("organizationName").ShouldBe(owner.OrganizationName);
        body.Text("number").ShouldBe(sent.Text("number"));
        body.Text("revision").ShouldBe("R0");
        body.Text("quoteDate").ShouldBe(Date(today.AddDays(-2)));
        body.Text("validUntil").ShouldBe(Date(today.AddDays(20)));
        body.Text("customerTitle").ShouldBe("Çağrı Işıklı İnşaat Ürün Şti.");
        body.Text("subject").ShouldBe("Güneş paneli");
        body.Text("amount").ShouldBe("1250000.50");
        body.Text("note").ShouldBe("Montaj dahil.");
        foreach (
            var hidden in new[]
            {
                "gulsen",
                "+90",
                "Gülşen",
                owner.UserName,
                owner.Email,
                "sent",
                "assignee",
                "status",
            }
        )
        {
            raw.ShouldNotContain(hidden, Case.Insensitive);
        }
    }

    [Fact]
    public async Task Pdf_is_bound_revision_document()
    {
        var (client, _, session, customer, today) = await TenantAsync("Müşteri PDF");
        using var disposeClient = client;
        var sent = await client.SentAsync(session, customer, "PDF konusu", today, today, "77.000");
        var token = (await QuoteShareLinkTests.CreateLinkOkAsync(client, session, sent.Id())).Text(
            "token"
        );

        using var response = await PdfAsync(factory.CreateClient(), token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/pdf");
        response
            .Content.Headers.ContentDisposition?.FileName?.Trim('"')
            .ShouldBe($"{sent.Text("number")}-R0.pdf");
        using var pdf = PdfDocument.Open(await response.Content.ReadAsByteArrayAsync());
        var text = string.Join(
            " ",
            pdf.GetPage(1)
                .GetWords()
                .Where(w => w.Letters.All(l => l.PointSize < 50))
                .Select(w => w.Text)
        );
        text.ShouldContain("PDF konusu", Case.Sensitive);
        text.ShouldContain("₺77.000,00 KDV hariç", Case.Sensitive);
        pdf.GetPage(1).Letters.Where(l => l.PointSize >= 50).ShouldBeEmpty();
    }

    [Fact]
    public async Task Expired_missing_revoked_renewed_links_give_same_response()
    {
        var (client, owner, session, customer, today) = await TenantAsync("Müşteri Geçersiz");
        using var disposeClient = client;
        var expiredQuote = await client.SentAsync(session, customer, "Süresi dolan", today, today);
        var expired = (
            await QuoteShareLinkTests.CreateLinkOkAsync(client, session, expiredQuote.Id())
        ).Text("token");
        var revokedQuote = await client.SentAsync(session, customer, "Geri alınan", today, today);
        var revoked = (
            await QuoteShareLinkTests.CreateLinkOkAsync(client, session, revokedQuote.Id())
        ).Text("token");
        using var revoke = await client.SendAsync(
            HttpMethod.Delete,
            QuoteShareLinkTests.LinkPath(revokedQuote.Id()),
            session
        );
        var renewedQuote = await client.SentAsync(session, customer, "Yenilenen", today, today);
        var renewed = (
            await QuoteShareLinkTests.CreateLinkOkAsync(client, session, renewedQuote.Id())
        ).Text("token");
        _ = await QuoteShareLinkTests.CreateLinkOkAsync(client, session, renewedQuote.Id());
        // 30 günlük sınırın kendisi domain testinde saatle sınanır (QuoteShareLinkTests, Expires_after_thirty_days);
        // burada paylaşılan sahte saati 30 gün ileri almak diğer testleri etkileyeceği için son geçerlilik geçmişe çekilir.
        var now = factory.Clock.GetUtcNow();
        await factory.WithTenantDbAsync(owner, db =>
            db.QuoteShareLinks.Where(l => l.QuoteId == expiredQuote.Id())
                .ExecuteUpdateAsync(set => set.SetProperty(l => l.ExpiresAt, now.AddSeconds(-1)))
        );
        var anonymous = factory.CreateClient();

        using var missing = await ViewAsync(
            anonymous,
            "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"
        );
        var expected = await missing.NotFoundBodyAsync();
        foreach (var token in new[] { expired, revoked, renewed, "", new string('x', 500) })
        {
            using var view = await ViewAsync(anonymous, token);
            (await view.NotFoundBodyAsync()).ShouldBe(expected);
            using var pdf = await PdfAsync(anonymous, token);
            pdf.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }

        using var nullToken = await ViewAsync(anonymous, null);
        (await nullToken.NotFoundBodyAsync()).ShouldBe(expected);
    }

    // VERIFY 1 F-1: oturumsuz uçta süre sınırı tam anında kapanır (ExpiresAt == şimdi → geçersiz); bir saniye
    // öncesinde açıktır. Sahte saat donuk ve tam saniyede olduğu için sınır belirlenimli (mikrosaniye kaybı yok).
    [Fact]
    public async Task Link_expires_exactly_at_its_expiry_instant()
    {
        var (client, owner, session, customer, today) = await TenantAsync("Müşteri Sınır");
        using var disposeClient = client;
        var sent = await client.SentAsync(session, customer, "Sınır", today, today);
        var token = (await QuoteShareLinkTests.CreateLinkOkAsync(client, session, sent.Id())).Text(
            "token"
        );
        var now = factory.Clock.GetUtcNow();
        now.Ticks.ShouldBe(
            now.Ticks - (now.Ticks % 10),
            "sahte saat mikrosaniye hassasiyetinde olmalı"
        );
        var anonymous = factory.CreateClient();

        Task SetExpiryAsync(DateTimeOffset expiresAt) =>
            factory.WithTenantDbAsync(owner, db =>
                db.QuoteShareLinks.Where(l => l.QuoteId == sent.Id())
                    .ExecuteUpdateAsync(set => set.SetProperty(l => l.ExpiresAt, expiresAt))
            );

        await SetExpiryAsync(now.AddSeconds(1));
        (await ViewAsync(anonymous, token)).StatusCode.ShouldBe(HttpStatusCode.OK);

        await SetExpiryAsync(now);
        (await ViewAsync(anonymous, token)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await PdfAsync(anonymous, token)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Revision_or_new_send_shows_updated_and_closed_shows_closed_without_details()
    {
        var (client, owner, session, customer, today) = await TenantAsync("Müşteri Değişti");
        using var disposeClient = client;
        var sent = await client.SentAsync(session, customer, "Değişecek", today, today, "50.000");
        var token = (await QuoteShareLinkTests.CreateLinkOkAsync(client, session, sent.Id())).Text(
            "token"
        );
        var anonymous = factory.CreateClient();
        (await ViewOkAsync(anonymous, token)).Text("state").ShouldBe("open");

        var revised = await client.OpenRevisionOkAsync(session, sent, today);
        AssertNoDetails(await ViewOkAsync(anonymous, token), "updated", owner.OrganizationName);

        var resent = await client.SendRevisionOkAsync(session, revised, today);
        AssertNoDetails(await ViewOkAsync(anonymous, token), "updated", owner.OrganizationName);
        (await PdfAsync(anonymous, token)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var fresh = (await QuoteShareLinkTests.CreateLinkOkAsync(client, session, sent.Id())).Text(
            "token"
        );
        (await ViewOkAsync(anonymous, fresh)).Text("revision").ShouldBe("R1");
        _ = await client.TransitionOkAsync(session, resent, "lost", today, "price");
        AssertNoDetails(await ViewOkAsync(anonymous, fresh), "closed", owner.OrganizationName);
        (await PdfAsync(anonymous, fresh)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static void AssertNoDetails(JsonElement body, string state, string organizationName)
    {
        body.Text("state").ShouldBe(state);
        body.Text("organizationName").ShouldBe(organizationName);
        foreach (
            var field in new[]
            {
                "number",
                "revision",
                "amount",
                "subject",
                "customerTitle",
                "quoteDate",
                "note",
            }
        )
        {
            body.Has(field).ShouldBeFalse(field);
        }

        body.GetRawText().ShouldNotContain("50000");
        body.GetRawText().ShouldNotContain("TKF-");
    }

    [Fact]
    public async Task Link_opens_only_its_own_quote()
    {
        var (client, ownerA, sessionA, customerA, today) = await TenantAsync("Müşteri A");
        using var disposeClient = client;
        var (clientB, _, sessionB, customerB, _) = await TenantAsync("Müşteri B");
        using var disposeClientB = clientB;
        var quoteA = await client.SentAsync(
            sessionA,
            customerA,
            "A konusu",
            today,
            today,
            "11.111"
        );
        var otherA = await client.SentAsync(
            sessionA,
            customerA,
            "A ikinci",
            today,
            today,
            "22.222"
        );
        var quoteB = await clientB.SentAsync(
            sessionB,
            customerB,
            "B konusu",
            today,
            today,
            "33.333"
        );
        var tokenA = (
            await QuoteShareLinkTests.CreateLinkOkAsync(client, sessionA, quoteA.Id())
        ).Text("token");
        var tokenB = (
            await QuoteShareLinkTests.CreateLinkOkAsync(clientB, sessionB, quoteB.Id())
        ).Text("token");
        var anonymous = factory.CreateClient();

        var a = await ViewOkAsync(anonymous, tokenA);
        var b = await ViewOkAsync(anonymous, tokenB);

        a.Text("subject").ShouldBe("A konusu");
        a.Text("organizationName").ShouldBe(ownerA.OrganizationName);
        b.Text("subject").ShouldBe("B konusu");
        b.Text("organizationName").ShouldNotBe(ownerA.OrganizationName);
        a.Text("number").ShouldNotBe(otherA.Text("number"));
        // Oturumsuz uç kurum ya da teklif kimliği kabul etmez: gövdeye eklenen alanlar yok sayılır.
        using var injected = await anonymous.PostAsJsonAsync(
            ViewPath,
            new
            {
                token = tokenA,
                organizationId = Guid.NewGuid(),
                quoteId = quoteB.Id(),
            }
        );
        (await injected.ReadElementAsync()).Text("subject").ShouldBe("A konusu");
        // Oturumlu bir kullanıcının kurumu da müşteri sayfasını etkilemez.
        var withSession = await client.SendAsync(
            HttpMethod.Post,
            ViewPath,
            sessionB,
            new { token = tokenA }
        );
        (await withSession.ReadElementAsync()).Text("subject").ShouldBe("A konusu");
    }

    [Fact]
    public async Task Logs_and_errors_hold_no_token_or_content_and_view_writes_nothing()
    {
        var (client, owner, session, customer, today) = await TenantAsync("Müşteri KVKK");
        using var disposeClient = client;
        var subject = $"Gizli konu {CustomerRequests.NewToken()}";
        var note = $"Gizli not {CustomerRequests.NewToken()}";
        var draft = await client.CreateQuoteOkAsync(
            session,
            QuoteRequests.RequiredBody(customer, subject, "88.888,88").With("note", note)
        );
        var sent = await client.TransitionOkAsync(session, draft, "sent", today);
        var logsBefore = factory.CapturedLogs.Count;
        var created = await QuoteShareLinkTests.CreateLinkOkAsync(client, session, sent.Id());
        var token = created.Text("token");
        var events = await factory.EventCountAsync(owner);
        var anonymous = factory.CreateClient();
        var errorBodies = new List<string>();

        _ = await ViewOkAsync(anonymous, token);
        using (var pdf = await PdfAsync(anonymous, token))
        {
            pdf.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        foreach (var bad in new[] { token + "x", token[..20] })
        {
            using var response = await ViewAsync(anonymous, bad);
            errorBodies.Add(await response.Content.ReadAsStringAsync());
        }

        (await factory.EventCountAsync(owner)).ShouldBe(events);
        var logs = factory.CapturedLogs.Skip(logsBefore).ToList();
        foreach (
            var secret in new[]
            {
                token,
                token[..20],
                Domain.Quotes.QuoteShareLink.Hash(token),
                subject,
                note,
                "Çağrı Işıklı",
                "88.888",
                "88888",
            }
        )
        {
            logs.ShouldNotContain(line => line.Contains(secret, StringComparison.Ordinal));
            errorBodies.ShouldNotContain(body => body.Contains(secret, StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task View_responds_under_two_seconds()
    {
        var (client, _, session, customer, today) = await TenantAsync("Müşteri Hız");
        using var disposeClient = client;
        var sent = await client.SentAsync(session, customer, "Hız", today, today);
        var token = (await QuoteShareLinkTests.CreateLinkOkAsync(client, session, sent.Id())).Text(
            "token"
        );
        var anonymous = factory.CreateClient();

        var watch = Stopwatch.StartNew();
        _ = await ViewOkAsync(anonymous, token);
        watch.Stop();

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(2));
    }
}
