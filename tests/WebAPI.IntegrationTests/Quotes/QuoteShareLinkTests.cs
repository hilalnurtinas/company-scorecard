using System.Net;
using System.Text.Json;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0029 — iç taraf: AC-1 (oluşturma; bağlantı bir kez, yalnız özet, geçerli sürüme bağlı, olay), AC-2 (yalnız
/// GÖNDERİLDİ; Finans ve Görüntüleyici 403), AC-4 (yenileme ve geri alma, olaylar bağlantısız), AC-7 (başka kurum).
/// Her test kendi kurumunda çalışır.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuoteShareLinkTests(ApiFactory factory)
{
    internal static string LinkPath(Guid quoteId) =>
        $"{QuoteRequests.BasePath}/{quoteId}/share-link";

    internal static async Task<JsonElement> CreateLinkOkAsync(
        HttpClient client,
        string session,
        Guid quoteId
    )
    {
        using var response = await client.SendAsync(HttpMethod.Post, LinkPath(quoteId), session);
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
        var customer = await client.CreateCustomerIdAsync(session, "Bağlantı Müşterisi");
        return (client, owner, session, customer, factory.Today());
    }

    private async Task<List<QuoteShareLink>> LinkRowsAsync(TestTenant tenant, Guid quoteId)
    {
        List<QuoteShareLink> rows = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            rows = await db
                .QuoteShareLinks.AsNoTracking()
                .Where(l => l.QuoteId == quoteId)
                .OrderBy(l => l.CreatedAt)
                .ToListAsync()
        );
        return rows;
    }

    private async Task<List<EventLogEntry>> LinkEventsAsync(TestTenant tenant, Guid quoteId)
    {
        List<EventLogEntry> rows = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            rows = await db
                .EventLog.AsNoTracking()
                .Where(e =>
                    e.EntityType == EventLogEntry.QuoteShareLinkEntityType
                    && e.RelatedEntityId == quoteId
                )
                .OrderBy(e => e.Sequence)
                .ToListAsync()
        );
        return rows;
    }

    [Fact]
    public async Task Owner_and_sales_create_link_once_hash_only_bound_to_current_revision()
    {
        var (client, owner, session, customer, today) = await TenantAsync("Bağlantı Oluştur");
        using var disposeClient = client;
        var sent = await client.SentAsync(session, customer, "Bağlantılı teklif", today, today);
        var r1 = await client.OpenRevisionOkAsync(session, sent, today);
        _ = await client.SendRevisionOkAsync(session, r1, today);

        var created = await CreateLinkOkAsync(client, session, sent.Id());

        var token = created.Text("token");
        token.Length.ShouldBe(43);
        created.Text("revision").ShouldBe("R1");
        var rows = await LinkRowsAsync(owner, sent.Id());
        rows.Count.ShouldBe(1);
        rows[0].TokenHash.ShouldBe(QuoteShareLink.Hash(token));
        rows[0].RevisionNo.ShouldBe(1);
        rows[0].ExpiresAt.ShouldBe(rows[0].CreatedAt.AddDays(30));
        var events = await LinkEventsAsync(owner, sent.Id());
        events.Select(e => e.Type).ShouldBe([EventLogType.QuoteShareLinkCreated]);
        events[0].RevisionNo.ShouldBe(1);

        // Durum bağlantıyı bir daha vermez; oluşturanın adı ve sürüm görünür.
        using var status = await client.SendAsync(HttpMethod.Get, LinkPath(sent.Id()), session);
        status.StatusCode.ShouldBe(HttpStatusCode.OK);
        var statusText = await status.Content.ReadAsStringAsync();
        statusText.ShouldNotContain(token);
        var statusBody = JsonDocument.Parse(statusText).RootElement;
        statusBody.Text("revision").ShouldBe("R1");
        statusBody.Text("createdByName").ShouldBe(owner.UserName);

        // Satış da oluşturabilir.
        var sales = await factory.AddUserAsync(owner, "Bağlantı Satış", UserRole.Sales);
        var salesSession = await client.TokenForAsync(factory, sales);
        _ = await CreateLinkOkAsync(client, salesSession, sent.Id());
    }

    [Fact]
    public async Task Create_rejected_unless_sent()
    {
        var (client, _, session, customer, today) = await TenantAsync("Bağlantı Durum");
        using var disposeClient = client;
        var draft = await client.DraftAsync(session, customer, "Taslak", today);
        var revised = await client.RevisedAsync(session, customer, "Revizyonda", today, today);
        var lost = await client.SentAsync(session, customer, "Kapanacak", today, today);
        _ = await client.TransitionOkAsync(session, lost, "lost", today, "price");

        foreach (var quote in new[] { draft, revised, lost })
        {
            using var response = await client.SendAsync(
                HttpMethod.Post,
                LinkPath(quote.Id()),
                session
            );
            await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, "quote.share_not_sent");
        }
    }

    [Fact]
    public async Task Finance_and_viewer_get_403()
    {
        var (client, owner, session, customer, today) = await TenantAsync("Bağlantı Rol");
        using var disposeClient = client;
        var sent = await client.SentAsync(session, customer, "Rol", today, today);
        _ = await CreateLinkOkAsync(client, session, sent.Id());
        var events = (await LinkEventsAsync(owner, sent.Id())).Count;

        foreach (var role in new[] { UserRole.Finance, UserRole.Viewer })
        {
            var user = await factory.AddUserAsync(owner, $"Bağlantı {role}", role);
            var readerSession = await client.TokenForAsync(factory, user);
            using var create = await client.SendAsync(
                HttpMethod.Post,
                LinkPath(sent.Id()),
                readerSession
            );
            await create.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
            using var revoke = await client.SendAsync(
                HttpMethod.Delete,
                LinkPath(sent.Id()),
                readerSession
            );
            await revoke.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
            using var status = await client.SendAsync(
                HttpMethod.Get,
                LinkPath(sent.Id()),
                readerSession
            );
            status.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        (await LinkEventsAsync(owner, sent.Id())).Count.ShouldBe(events);
        (await LinkRowsAsync(owner, sent.Id())).Count(l => l.RevokedAt == null).ShouldBe(1);
    }

    [Fact]
    public async Task Renew_invalidates_old_link()
    {
        var (client, owner, session, customer, today) = await TenantAsync("Bağlantı Yenile");
        using var disposeClient = client;
        var sent = await client.SentAsync(session, customer, "Yenile", today, today);
        var first = (await CreateLinkOkAsync(client, session, sent.Id())).Text("token");

        var second = (await CreateLinkOkAsync(client, session, sent.Id())).Text("token");

        second.ShouldNotBe(first);
        (await SharedQuoteTests.ViewAsync(client, first)).StatusCode.ShouldBe(
            HttpStatusCode.NotFound
        );
        (await SharedQuoteTests.ViewAsync(client, second)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var rows = await LinkRowsAsync(owner, sent.Id());
        rows.Count.ShouldBe(2);
        rows.Count(l => l.RevokedAt == null).ShouldBe(1);
        (await LinkEventsAsync(owner, sent.Id()))
            .Select(e => e.Type)
            .ShouldBe([EventLogType.QuoteShareLinkCreated, EventLogType.QuoteShareLinkRenewed]);
    }

    [Fact]
    public async Task Revoke_invalidates_link()
    {
        var (client, owner, session, customer, today) = await TenantAsync("Bağlantı Geri Al");
        using var disposeClient = client;
        var sent = await client.SentAsync(session, customer, "Geri al", today, today);
        var token = (await CreateLinkOkAsync(client, session, sent.Id())).Text("token");

        using var revoke = await client.SendAsync(HttpMethod.Delete, LinkPath(sent.Id()), session);

        revoke.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SharedQuoteTests.ViewAsync(client, token)).StatusCode.ShouldBe(
            HttpStatusCode.NotFound
        );
        using var status = await client.SendAsync(HttpMethod.Get, LinkPath(sent.Id()), session);
        status.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var again = await client.SendAsync(HttpMethod.Delete, LinkPath(sent.Id()), session);
        again.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await LinkEventsAsync(owner, sent.Id()))
            .Select(e => e.Type)
            .ShouldBe([EventLogType.QuoteShareLinkCreated, EventLogType.QuoteShareLinkRevoked]);
    }

    [Fact]
    public async Task Events_written_without_token()
    {
        var (client, owner, session, customer, today) = await TenantAsync("Bağlantı Olay");
        using var disposeClient = client;
        var sent = await client.SentAsync(session, customer, "Olay", today, today);
        var token = (await CreateLinkOkAsync(client, session, sent.Id())).Text("token");
        using var revoke = await client.SendAsync(HttpMethod.Delete, LinkPath(sent.Id()), session);

        var events = await LinkEventsAsync(owner, sent.Id());
        var hash = QuoteShareLink.Hash(token);
        foreach (var entry in events)
        {
            foreach (
                var value in typeof(EventLogEntry)
                    .GetProperties()
                    .Select(p => p.GetValue(entry)?.ToString() ?? "")
            )
            {
                value.ShouldNotContain(token);
                value.ShouldNotContain(hash);
            }
        }

        // Teklif Geçmiş'i bağlantı olaylarını göstermez (plan 0029 R3).
        using var history = await client.SendAsync(
            HttpMethod.Get,
            $"{QuoteRequests.BasePath}/{sent.Id()}/history",
            session
        );
        history.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await history.ReadElementAsync()).GetArrayLength().ShouldBe(2);
    }

    [Fact]
    public async Task Other_org_quote_is_not_found()
    {
        using var client = factory.CreateClient();
        var tenantB = await client.TokenForAsync(factory, factory.TenantB);
        var bCustomer = await client.CreateCustomerIdAsync(
            tenantB,
            $"Gizli B Bağlantı {CustomerRequests.NewToken()}"
        );
        var today = factory.Today();
        var bQuote = await client.SentAsync(tenantB, bCustomer, "Gizli B", today, today);
        _ = await CreateLinkOkAsync(client, tenantB, bQuote.Id());
        var bRows = (await LinkRowsAsync(factory.TenantB, bQuote.Id())).Count;
        var tenantA = await client.TokenForAsync(factory, factory.TenantA);

        using var random = await client.SendAsync(
            HttpMethod.Get,
            LinkPath(Guid.CreateVersion7()),
            tenantA
        );
        var notFound = await random.NotFoundBodyAsync();
        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Get, HttpMethod.Delete })
        {
            using var response = await client.SendAsync(method, LinkPath(bQuote.Id()), tenantA);
            (await response.NotFoundBodyAsync()).ShouldBe(notFound);
        }

        (await LinkRowsAsync(factory.TenantB, bQuote.Id())).Count.ShouldBe(bRows);
        (await LinkRowsAsync(factory.TenantB, bQuote.Id()))
            .Count(l => l.RevokedAt == null)
            .ShouldBe(1);
    }

    // Review 1 M-1: aynı teklif için eşzamanlı iki oluşturma — ikisi de açık bağlantıları okuduktan sonra buluşur
    // (belirlenimli), biri 200, diğeri kısmi tekil indekse takılıp 409; tek açık satır ve tek olay kalır.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Concurrent_creates_leave_one_open_link_and_one_event(bool withActiveLink)
    {
        var (client, owner, session, customer, today) = await TenantAsync("Bağlantı Yarış");
        using var disposeClient = client;
        var sent = await client.SentAsync(session, customer, "Yarış", today, today);
        if (withActiveLink)
        {
            _ = await CreateLinkOkAsync(client, session, sent.Id());
        }

        var eventsBefore = (await LinkEventsAsync(owner, sent.Id())).Count;
        factory.ShareLinkHooks.RendezvousAfterListOpen(owner.OrganizationId, 2);
        using var second = factory.CreateClient();

        var responses = await Task.WhenAll(
            client.SendAsync(HttpMethod.Post, LinkPath(sent.Id()), session),
            second.SendAsync(HttpMethod.Post, LinkPath(sent.Id()), session)
        );

        responses
            .Select(r => r.StatusCode)
            .Order()
            .ShouldBe([HttpStatusCode.OK, HttpStatusCode.Conflict]);
        var conflict = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
        await conflict.ShouldBeProblemAsync(
            HttpStatusCode.Conflict,
            "quote.share_concurrency_conflict"
        );
        var token = (
            await responses.Single(r => r.StatusCode == HttpStatusCode.OK).ReadElementAsync()
        ).Text("token");
        var rows = await LinkRowsAsync(owner, sent.Id());
        rows.Count(l => l.RevokedAt == null).ShouldBe(1);
        rows.Single(l => l.RevokedAt == null).TokenHash.ShouldBe(QuoteShareLink.Hash(token));
        (await LinkEventsAsync(owner, sent.Id())).Count.ShouldBe(eventsBefore + 1);
        (await SharedQuoteTests.ViewAsync(client, token)).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var status = await client.SendAsync(HttpMethod.Get, LinkPath(sent.Id()), session);
        status.StatusCode.ShouldBe(HttpStatusCode.OK);
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }
}
