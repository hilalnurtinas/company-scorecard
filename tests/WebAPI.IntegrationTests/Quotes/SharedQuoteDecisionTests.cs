using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0030 — müşteri onayı/reddi: AC-1 (onay), AC-2 (red), AC-3 (doğrulama ve sınırlar), AC-4 (tek karar,
/// eşzamanlılık, yenilenen bağlantı, durum geçişi yarışı), AC-5 (geçersiz/güncellendi/kapalı: yazılmaz), AC-7 (panel,
/// Geçmiş, dört rol), AC-8 (izolasyon), AC-9 (loglar, hata yanıtları, olay kaydı), AC-10 (hız).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class SharedQuoteDecisionTests(ApiFactory factory)
{
    private const string DecisionPath = "/api/shared-quotes/decision";

    private static string DecisionsPath(Guid quoteId) =>
        $"/api/quotes/{quoteId}/customer-decisions";

    private static Task<HttpResponseMessage> DecideAsync(HttpClient client, object body) =>
        client.PostAsJsonAsync(DecisionPath, body);

    private static object Approve(string? token, string name = "Can Yıldız") =>
        new
        {
            token,
            decision = "approve",
            name,
            confirmed = true,
        };

    private static object Reject(string? token, string? reason, string name = "Can Yıldız") =>
        new
        {
            token,
            decision = "reject",
            name,
            reason,
            confirmed = true,
        };

    private static async Task<JsonElement> DecideOkAsync(HttpClient client, object body)
    {
        using var response = await DecideAsync(client, body);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    private async Task<Scenario> SentWithLinkAsync(string name, string amount = "195.000,00")
    {
        var client = factory.CreateClient();
        var owner = await factory.AddTenantAsync(
            $"{name} {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        var session = await client.TokenForAsync(factory, owner);
        var customer = (
            await client.CreateCustomerOkAsync(session, new { title = "Meltem Turizm Ltd." })
        ).Id();
        var today = factory.Today();
        var sent = await client.SentAsync(
            session,
            customer,
            "Havuz ısı pompası",
            today,
            today,
            amount
        );
        var token = (await QuoteShareLinkTests.CreateLinkOkAsync(client, session, sent.Id())).Text(
            "token"
        );
        return new Scenario(client, owner, session, sent, token, today);
    }

    private sealed record Scenario(
        HttpClient Client,
        TestTenant Owner,
        string Session,
        JsonElement Quote,
        string Token,
        DateOnly Today
    );

    private async Task<List<CustomerDecision>> DecisionsInDbAsync(TestTenant tenant, Guid quoteId)
    {
        var decisions = new List<CustomerDecision>();
        await factory.WithTenantDbAsync(tenant, async db =>
            decisions.AddRange(
                await db
                    .CustomerDecisions.AsNoTracking()
                    .Where(d => d.QuoteId == quoteId)
                    .ToListAsync()
            )
        );
        return decisions;
    }

    private async Task<List<EventLogEntry>> DecisionEventsAsync(TestTenant tenant, Guid quoteId)
    {
        var events = new List<EventLogEntry>();
        await factory.WithTenantDbAsync(tenant, async db =>
            events.AddRange(
                await db
                    .EventLog.AsNoTracking()
                    .Where(e =>
                        e.EntityType == EventLogEntry.CustomerDecisionEntityType
                        && e.RelatedEntityId == quoteId
                    )
                    .ToListAsync()
            )
        );
        return events;
    }

    private async Task<JsonElement> QuoteOkAsync(Scenario s)
    {
        using var response = await s.Client.SendAsync(
            HttpMethod.Get,
            $"/api/quotes/{s.Quote.Id()}",
            s.Session
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.ReadElementAsync();
    }

    [Fact]
    public async Task Approve_records_bound_revision_and_leaves_quote_unchanged()
    {
        var s = await SentWithLinkAsync("Onay");
        using var disposeClient = s.Client;
        var before = await QuoteOkAsync(s);

        var result = await DecideOkAsync(factory.CreateClient(), Approve(s.Token, "  Can Yıldız "));

        result.Text("outcome").ShouldBe("recorded");
        var page = result.GetProperty("page");
        page.Text("state").ShouldBe("open");
        page.Text("subject").ShouldBe("Havuz ısı pompası");
        var decision = page.GetProperty("decision");
        decision.Text("kind").ShouldBe("approved");
        decision.Text("name").ShouldBe("Can Yıldız");
        decision.Text("revision").ShouldBe("R0");
        decision.Has("reason").ShouldBeFalse();
        DateTimeOffset
            .Parse(decision.Text("decidedAt"), System.Globalization.CultureInfo.InvariantCulture)
            .ShouldBe(factory.Clock.GetUtcNow());

        var after = await QuoteOkAsync(s);
        after.Text("status").ShouldBe("sent");
        after.Text("amount").ShouldBe(before.Text("amount"));
        after.Text("currentRevision").ShouldBe("R0");
        after.Version().ShouldBe(before.Version());
        var stored = (await DecisionsInDbAsync(s.Owner, s.Quote.Id())).ShouldHaveSingleItem();
        stored.RevisionNo.ShouldBe(0);
        stored.Kind.ShouldBe(CustomerDecisionKind.Approved);
        var entry = (await DecisionEventsAsync(s.Owner, s.Quote.Id())).ShouldHaveSingleItem();
        entry.Type.ShouldBe(EventLogType.CustomerApproved);
        entry.RevisionNo.ShouldBe(0);
        entry.UserId.ShouldBeNull();

        // Sayfa yeniden açılınca karar görünür.
        using var view = await SharedQuoteTests.ViewAsync(factory.CreateClient(), s.Token);
        (await view.ReadElementAsync()).GetProperty("decision").Text("kind").ShouldBe("approved");
    }

    [Fact]
    public async Task Reject_with_and_without_reason_leaves_quote_unchanged()
    {
        var withReason = await SentWithLinkAsync("Red Gerekçeli");
        using var disposeA = withReason.Client;
        var without = await SentWithLinkAsync("Red Gerekçesiz");
        using var disposeB = without.Client;
        var anonymous = factory.CreateClient();

        var first = await DecideOkAsync(
            anonymous,
            Reject(withReason.Token, "  Bütçemiz ₺170.000 ile sınırlı.\nMontaj dahil olabilir mi? ")
        );
        var second = await DecideOkAsync(anonymous, Reject(without.Token, "   "));

        first.Text("outcome").ShouldBe("recorded");
        var a = first.GetProperty("page").GetProperty("decision");
        a.Text("kind").ShouldBe("rejected");
        a.Text("reason").ShouldBe("Bütçemiz ₺170.000 ile sınırlı.\nMontaj dahil olabilir mi?");
        var b = second.GetProperty("page").GetProperty("decision");
        b.Text("kind").ShouldBe("rejected");
        b.Has("reason").ShouldBeFalse();
        (await DecisionsInDbAsync(without.Owner, without.Quote.Id()))
            .ShouldHaveSingleItem()
            .Reason.ShouldBeNull();
        foreach (var s in new[] { withReason, without })
        {
            (await QuoteOkAsync(s)).Text("status").ShouldBe("sent");
            (await DecisionEventsAsync(s.Owner, s.Quote.Id()))
                .ShouldHaveSingleItem()
                .Type.ShouldBe(EventLogType.CustomerRejected);
        }
    }

    [Fact]
    public async Task Invalid_input_writes_nothing()
    {
        var s = await SentWithLinkAsync("Doğrulama");
        using var disposeClient = s.Client;
        var anonymous = factory.CreateClient();
        var invalid = new (object Body, string Field)[]
        {
            (
                new
                {
                    token = s.Token,
                    decision = "approve",
                    name = "",
                    confirmed = true,
                },
                "name"
            ),
            (
                new
                {
                    token = s.Token,
                    decision = "approve",
                    name = "   ",
                    confirmed = true,
                },
                "name"
            ),
            (
                new
                {
                    token = s.Token,
                    decision = "approve",
                    name = new string('a', 101),
                    confirmed = true,
                },
                "name"
            ),
            (
                new
                {
                    token = s.Token,
                    decision = "approve",
                    name = "Can\nYıldız",
                    confirmed = true,
                },
                "name"
            ),
            (
                new
                {
                    token = s.Token,
                    decision = "approve",
                    name = "Can",
                    confirmed = false,
                },
                "confirmed"
            ),
            (
                new
                {
                    token = s.Token,
                    decision = "approve",
                    name = "Can",
                },
                "confirmed"
            ),
            (
                new
                {
                    token = s.Token,
                    decision = "reject",
                    name = "Can",
                    reason = new string('r', 501),
                    confirmed = true,
                },
                "reason"
            ),
            (
                new
                {
                    token = s.Token,
                    decision = "approve",
                    name = "Can",
                    reason = "onayda gerekçe",
                    confirmed = true,
                },
                "reason"
            ),
            (
                new
                {
                    token = s.Token,
                    decision = "reject",
                    name = "Can",
                    reason = "a\u0000b",
                    confirmed = true,
                },
                "reason"
            ),
            (
                new
                {
                    token = s.Token,
                    decision = "maybe",
                    name = "Can",
                    confirmed = true,
                },
                "kind"
            ),
            (
                new
                {
                    token = s.Token,
                    name = "Can",
                    confirmed = true,
                },
                "kind"
            ),
        };
        foreach (var (body, field) in invalid)
        {
            using var response = await DecideAsync(anonymous, body);
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, field);
            var problem = await response.ReadElementAsync();
            problem.GetProperty("errors").TryGetProperty(field, out _).ShouldBeTrue(field);
        }

        (await DecisionsInDbAsync(s.Owner, s.Quote.Id())).ShouldBeEmpty();
        (await DecisionEventsAsync(s.Owner, s.Quote.Id())).ShouldBeEmpty();
    }

    [Fact]
    public async Task Boundary_values_are_accepted_and_html_stays_plain_text()
    {
        var oneChar = await SentWithLinkAsync("Sınır 1");
        using var d1 = oneChar.Client;
        var hundred = await SentWithLinkAsync("Sınır 100");
        using var d2 = hundred.Client;
        var html = await SentWithLinkAsync("Sınır HTML");
        using var d3 = html.Client;
        var anonymous = factory.CreateClient();
        var reason500 = new string('ğ', 500);
        var name100 = "Ö" + new string('ş', 99);

        (await DecideOkAsync(anonymous, Approve(oneChar.Token, "Ç")))
            .Text("outcome")
            .ShouldBe("recorded");
        (await DecideOkAsync(anonymous, Reject(hundred.Token, reason500, name100)))
            .GetProperty("page")
            .GetProperty("decision")
            .Text("reason")
            .Length.ShouldBe(500);
        var stored = await DecideOkAsync(
            anonymous,
            Reject(html.Token, "<img src=x onerror=alert(1)>", "<b>Can</b>")
        );

        var decision = stored.GetProperty("page").GetProperty("decision");
        decision.Text("name").ShouldBe("<b>Can</b>");
        decision.Text("reason").ShouldBe("<img src=x onerror=alert(1)>");
        (await DecisionsInDbAsync(hundred.Owner, hundred.Quote.Id()))
            .ShouldHaveSingleItem()
            .Name.ShouldBe(name100);
    }

    [Fact]
    public async Task Second_decision_rejected_sequential_and_concurrent()
    {
        var sequential = await SentWithLinkAsync("Tek Karar");
        using var d1 = sequential.Client;
        var anonymous = factory.CreateClient();

        (await DecideOkAsync(anonymous, Approve(sequential.Token)))
            .Text("outcome")
            .ShouldBe("recorded");
        var again = await DecideOkAsync(anonymous, Reject(sequential.Token, "fikrim değişti"));

        again.Text("outcome").ShouldBe("already_decided");
        again.GetProperty("page").GetProperty("decision").Text("kind").ShouldBe("approved");
        (await DecisionsInDbAsync(sequential.Owner, sequential.Quote.Id())).Count.ShouldBe(1);

        // Eşzamanlı: aynı anda gönderilen istekler arasında tek kayıt kalır.
        var concurrent = await SentWithLinkAsync("Eşzamanlı Karar");
        using var d2 = concurrent.Client;
        var requests = Enumerable
            .Range(0, 6)
            .Select(i =>
                DecideAsync(
                    factory.CreateClient(),
                    i % 2 == 0
                        ? Approve(concurrent.Token, $"Kişi {i}")
                        : Reject(concurrent.Token, null, $"Kişi {i}")
                )
            )
            .ToList();
        var responses = await Task.WhenAll(requests);
        var outcomes = new List<string>();
        foreach (var response in responses)
        {
            using (response)
            {
                response.StatusCode.ShouldBe(HttpStatusCode.OK);
                outcomes.Add((await response.ReadElementAsync()).Text("outcome"));
            }
        }

        outcomes.Count(o => o == "recorded").ShouldBe(1);
        outcomes.Count(o => o == "already_decided").ShouldBe(5);
        (await DecisionsInDbAsync(concurrent.Owner, concurrent.Quote.Id())).Count.ShouldBe(1);
        (await DecisionEventsAsync(concurrent.Owner, concurrent.Quote.Id())).Count.ShouldBe(1);
    }

    /// <summary>
    /// AC-4 (VERIFY 1 F-1): uygulama denetimini aynı anda geçen ikinci karar veritabanındaki tekil
    /// <c>(quote_id, revision_no)</c> indeksine takılır. Belirlenimli: ilk karar açık bir işlemde eklenir (henüz
    /// görünmez), API isteği indeks beklemesinde durur; ilk işlem tamamlanınca istek <c>already_decided</c> döner ve
    /// tek kayıt kalır.
    /// </summary>
    [Fact]
    public async Task Concurrent_second_decision_hits_unique_index_and_is_already_decided()
    {
        var s = await SentWithLinkAsync("Eşzamanlı İndeks");
        using var disposeClient = s.Client;
        var linkId = Guid.Empty;
        await factory.WithTenantDbAsync(s.Owner, async ctx =>
            linkId = await ctx
                .QuoteShareLinks.Where(l => l.QuoteId == s.Quote.Id())
                .Select(l => l.Id)
                .SingleAsync()
        );
        await using (var connection = await OpenAsync(s.Owner))
        {
            await using var transaction = await connection.BeginTransactionAsync();
            await using (
                var insert = new NpgsqlCommand(
                    """
                    INSERT INTO customer_decisions
                        (id, organization_id, quote_id, revision_no, share_link_id, kind, name, decided_at)
                    VALUES (@id, @org, @quote, 0, @link, 'Approved', 'İlk Karar', now())
                    """,
                    connection,
                    transaction
                )
            )
            {
                insert.Parameters.AddWithValue("id", Guid.CreateVersion7());
                insert.Parameters.AddWithValue("org", s.Owner.OrganizationId);
                insert.Parameters.AddWithValue("quote", s.Quote.Id());
                insert.Parameters.AddWithValue("link", linkId);
                (await insert.ExecuteNonQueryAsync()).ShouldBe(1);
            }

            var pending = DecideAsync(
                factory.CreateClient(),
                Reject(s.Token, "ikinci", "İkinci Kişi")
            );
            await Task.Delay(TimeSpan.FromMilliseconds(500));
            pending.IsCompleted.ShouldBeFalse("ikinci karar tekil indekste ilk kararı beklemeli");
            await transaction.CommitAsync();
            using var response = await pending;
            response.StatusCode.ShouldBe(
                HttpStatusCode.OK,
                await response.Content.ReadAsStringAsync()
            );
            var result = await response.ReadElementAsync();
            result.Text("outcome").ShouldBe("already_decided");
            result.GetProperty("page").GetProperty("decision").Text("name").ShouldBe("İlk Karar");
        }

        var stored = (await DecisionsInDbAsync(s.Owner, s.Quote.Id())).ShouldHaveSingleItem();
        stored.Name.ShouldBe("İlk Karar");
        (await DecisionEventsAsync(s.Owner, s.Quote.Id())).ShouldBeEmpty();
    }

    [Fact]
    public async Task Renewed_link_shows_same_decision()
    {
        var s = await SentWithLinkAsync("Yenilenen Bağlantı");
        using var disposeClient = s.Client;
        var anonymous = factory.CreateClient();
        _ = await DecideOkAsync(anonymous, Reject(s.Token, "pahalı"));

        var renewed = (
            await QuoteShareLinkTests.CreateLinkOkAsync(s.Client, s.Session, s.Quote.Id())
        ).Text("token");
        using var view = await SharedQuoteTests.ViewAsync(anonymous, renewed);
        var page = await view.ReadElementAsync();
        page.GetProperty("decision").Text("kind").ShouldBe("rejected");
        page.GetProperty("decision").Text("reason").ShouldBe("pahalı");

        var again = await DecideOkAsync(anonymous, Approve(renewed));
        again.Text("outcome").ShouldBe("already_decided");
        (await DecisionsInDbAsync(s.Owner, s.Quote.Id())).Count.ShouldBe(1);
    }

    /// <summary>
    /// Plan 0030 R2: karar ile durum geçişi yarışında önce tamamlanan geçerlidir. (a) Geçiş teklif satırını tutarken
    /// gelen karar bekler, geçiş tamamlanınca teklifi açık bulmaz ve yazılmaz. (b) Karar teklif satırını tutarken gelen
    /// geçiş bekler; karar tamamlanınca geçiş yürür ve karar kalır.
    /// </summary>
    [Fact]
    public async Task Decision_racing_transition_first_completed_wins()
    {
        // (a) Geçiş önce: açık bir işlemde teklif REVİZYONDA'ya alınır (henüz tamamlanmadı).
        var a = await SentWithLinkAsync("Yarış Geçiş Önce");
        using var da = a.Client;
        await using (var connection = await OpenAsync(a.Owner))
        {
            await using var transaction = await connection.BeginTransactionAsync();
            await using (
                var update = new NpgsqlCommand(
                    "UPDATE quotes SET status = 'Revised' WHERE id = @id",
                    connection,
                    transaction
                )
            )
            {
                update.Parameters.AddWithValue("id", a.Quote.Id());
                (await update.ExecuteNonQueryAsync()).ShouldBe(1);
            }

            var pending = DecideAsync(factory.CreateClient(), Approve(a.Token));
            await Task.Delay(TimeSpan.FromMilliseconds(500));
            pending.IsCompleted.ShouldBeFalse("karar, teklif satırındaki geçişi beklemeli");
            await transaction.CommitAsync();
            using var response = await pending;
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            var result = await response.ReadElementAsync();
            result.Text("outcome").ShouldBe("not_open");
            result.GetProperty("page").Text("state").ShouldBe("updated");
        }

        (await DecisionsInDbAsync(a.Owner, a.Quote.Id())).ShouldBeEmpty();
        (await DecisionEventsAsync(a.Owner, a.Quote.Id())).ShouldBeEmpty();

        // (b) Karar önce: açık bir işlemde karar eklenir (tetikleyici teklif satırını FOR SHARE tutar).
        var b = await SentWithLinkAsync("Yarış Karar Önce");
        using var db = b.Client;
        var linkId = Guid.Empty;
        await factory.WithTenantDbAsync(b.Owner, async ctx =>
            linkId = await ctx
                .QuoteShareLinks.Where(l => l.QuoteId == b.Quote.Id())
                .Select(l => l.Id)
                .SingleAsync()
        );
        await using (var connection = await OpenAsync(b.Owner))
        {
            await using var transaction = await connection.BeginTransactionAsync();
            await using (
                var insert = new NpgsqlCommand(
                    """
                    INSERT INTO customer_decisions
                        (id, organization_id, quote_id, revision_no, share_link_id, kind, name, decided_at)
                    VALUES (@id, @org, @quote, 0, @link, 'Approved', 'Yarış', now())
                    """,
                    connection,
                    transaction
                )
            )
            {
                insert.Parameters.AddWithValue("id", Guid.CreateVersion7());
                insert.Parameters.AddWithValue("org", b.Owner.OrganizationId);
                insert.Parameters.AddWithValue("quote", b.Quote.Id());
                insert.Parameters.AddWithValue("link", linkId);
                (await insert.ExecuteNonQueryAsync()).ShouldBe(1);
            }

            var pending = b.Client.TransitionQuoteAsync(
                b.Session,
                b.Quote.Id(),
                QuoteTransitionRequests.TransitionBody(
                    "revised",
                    b.Today,
                    b.Quote.Version(),
                    null,
                    null
                )
            );
            await Task.Delay(TimeSpan.FromMilliseconds(500));
            pending.IsCompleted.ShouldBeFalse("geçiş, teklif satırındaki kararı beklemeli");
            await transaction.CommitAsync();
            using var response = await pending;
            response.StatusCode.ShouldBe(
                HttpStatusCode.OK,
                await response.Content.ReadAsStringAsync()
            );
        }

        (await DecisionsInDbAsync(b.Owner, b.Quote.Id())).ShouldHaveSingleItem();
        (await QuoteOkAsync(b)).Text("status").ShouldBe("revised");
    }

    private async Task<NpgsqlConnection> OpenAsync(TestTenant tenant)
    {
        string? connectionString = null;
        await factory.WithTenantDbAsync(tenant, ctx =>
        {
            connectionString = ctx.Database.GetConnectionString();
            return Task.CompletedTask;
        });
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        return connection;
    }

    [Fact]
    public async Task Invalid_expired_updated_closed_reject_decision_and_write_nothing()
    {
        var anonymous = factory.CreateClient();

        // Geçersiz bağlantılar: 0029'un tek 404 yanıtı.
        var revoked = await SentWithLinkAsync("Karar Geri Alınan");
        using var d1 = revoked.Client;
        using (
            await revoked.Client.SendAsync(
                HttpMethod.Delete,
                QuoteShareLinkTests.LinkPath(revoked.Quote.Id()),
                revoked.Session
            )
        ) { }

        var renewed = await SentWithLinkAsync("Karar Yenilenen");
        using var d2 = renewed.Client;
        _ = await QuoteShareLinkTests.CreateLinkOkAsync(
            renewed.Client,
            renewed.Session,
            renewed.Quote.Id()
        );

        var expired = await SentWithLinkAsync("Karar Süresi Dolan");
        using var d3 = expired.Client;
        var now = factory.Clock.GetUtcNow();
        await factory.WithTenantDbAsync(expired.Owner, ctx =>
            ctx.QuoteShareLinks.Where(l => l.QuoteId == expired.Quote.Id())
                .ExecuteUpdateAsync(set => set.SetProperty(l => l.ExpiresAt, now))
        );

        using var missingResponse = await DecideAsync(
            anonymous,
            Approve("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")
        );
        var expected = await missingResponse.NotFoundBodyAsync();
        foreach (var s in new[] { revoked, renewed, expired })
        {
            using var response = await DecideAsync(anonymous, Approve(s.Token));
            (await response.NotFoundBodyAsync()).ShouldBe(expected);
            (await DecisionsInDbAsync(s.Owner, s.Quote.Id())).ShouldBeEmpty();
        }

        using (var nullToken = await DecideAsync(anonymous, Approve(null)))
        {
            (await nullToken.NotFoundBodyAsync()).ShouldBe(expected);
        }

        // Güncellendi (revizyon açıldı; yeni sürüm gönderildi) ve kapalı: not_open, ayrıntı yok.
        var revised = await SentWithLinkAsync("Karar Revizyon");
        using var d4 = revised.Client;
        var opened = await revised.Client.OpenRevisionOkAsync(
            revised.Session,
            revised.Quote,
            revised.Today
        );
        await AssertNotOpenAsync(anonymous, revised, "updated");

        _ = await revised.Client.SendRevisionOkAsync(revised.Session, opened, revised.Today);
        await AssertNotOpenAsync(anonymous, revised, "updated");

        var lost = await SentWithLinkAsync("Karar Kapalı");
        using var d5 = lost.Client;
        _ = await lost.Client.TransitionOkAsync(
            lost.Session,
            lost.Quote,
            "lost",
            lost.Today,
            "price"
        );
        await AssertNotOpenAsync(anonymous, lost, "closed");
    }

    private async Task AssertNotOpenAsync(HttpClient anonymous, Scenario s, string state)
    {
        var result = await DecideOkAsync(anonymous, Approve(s.Token));
        result.Text("outcome").ShouldBe("not_open");
        var page = result.GetProperty("page");
        page.Text("state").ShouldBe(state);
        page.Has("decision").ShouldBeFalse();
        page.Has("number").ShouldBeFalse();
        page.Has("amount").ShouldBeFalse();
        (await DecisionsInDbAsync(s.Owner, s.Quote.Id())).ShouldBeEmpty();
        (await DecisionEventsAsync(s.Owner, s.Quote.Id())).ShouldBeEmpty();
    }

    [Fact]
    public async Task Panel_shows_decisions_waiting_and_history_actor()
    {
        var s = await SentWithLinkAsync("Panel Karar");
        using var disposeClient = s.Client;
        var sales = await factory.AddUserAsync(s.Owner, "Satış Kişisi", UserRole.Sales);
        var finance = await factory.AddUserAsync(s.Owner, "Finans Kişisi", UserRole.Finance);
        var viewer = await factory.AddUserAsync(s.Owner, "Görüntüleyici", UserRole.Viewer);
        var sessions = new List<string> { s.Session };
        foreach (var user in new[] { sales, finance, viewer })
        {
            sessions.Add(await s.Client.TokenForAsync(factory, user));
        }

        // Bekleniyor: GÖNDERİLDİ, geçerli sürüme bağlı etkin bağlantı, karar yok.
        var waiting = await DecisionsOkAsync(s.Client, s.Session, s.Quote.Id());
        waiting.Text("waitingRevision").ShouldBe("R0");
        waiting.GetProperty("decisions").GetArrayLength().ShouldBe(0);

        _ = await DecideOkAsync(factory.CreateClient(), Reject(s.Token, "Bütçe yetmiyor"));

        foreach (var session in sessions)
        {
            var panel = await DecisionsOkAsync(s.Client, session, s.Quote.Id());
            panel.Has("waitingRevision").ShouldBeFalse();
            var decision = panel.GetProperty("decisions").EnumerateArray().ShouldHaveSingleItem();
            decision.Text("kind").ShouldBe("rejected");
            decision.Text("revision").ShouldBe("R0");
            decision.Text("name").ShouldBe("Can Yıldız");
            decision.Text("reason").ShouldBe("Bütçe yetmiyor");
        }

        var history = await s.Client.HistoryOkAsync(s.Session, s.Quote.Id());
        var row = history.Single(e => e.Text("type") == "customer_rejected");
        row.Text("userName").ShouldBe("Müşteri bağlantısı");
        row.Text("revision").ShouldBe("R0");
        string.Join("\n", history.Select(h => h.GetRawText())).ShouldNotContain("Can Yıldız");

        // Revize edilip yeni sürüm gönderilince geçmiş karar panelde kalır; yeni sürüm için bekleniyor (yeni bağlantı).
        var opened = await s.Client.OpenRevisionOkAsync(s.Session, s.Quote, s.Today);
        var revisedPanel = await DecisionsOkAsync(s.Client, s.Session, s.Quote.Id());
        revisedPanel.Has("waitingRevision").ShouldBeFalse();
        revisedPanel.GetProperty("decisions").GetArrayLength().ShouldBe(1);
        _ = await s.Client.SendRevisionOkAsync(s.Session, opened, s.Today);
        (await DecisionsOkAsync(s.Client, s.Session, s.Quote.Id()))
            .Has("waitingRevision")
            .ShouldBeFalse("eski bağlantı R0'a bağlı");
        _ = await QuoteShareLinkTests.CreateLinkOkAsync(s.Client, s.Session, s.Quote.Id());
        (await DecisionsOkAsync(s.Client, s.Session, s.Quote.Id()))
            .Text("waitingRevision")
            .ShouldBe("R1");
    }

    private static async Task<JsonElement> DecisionsOkAsync(
        HttpClient client,
        string session,
        Guid quoteId
    )
    {
        using var response = await client.SendAsync(
            HttpMethod.Get,
            DecisionsPath(quoteId),
            session
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    [Fact]
    public async Task Link_writes_only_its_own_quote_and_rejects_ids()
    {
        var a = await SentWithLinkAsync("Karar İzolasyon A");
        using var da = a.Client;
        var b = await SentWithLinkAsync("Karar İzolasyon B");
        using var dbc = b.Client;

        // Gövdeye eklenen kurum, teklif ve sürüm kimlikleri yok sayılır: karar bağlantının teklifine yazılır.
        using var injected = await DecideAsync(
            factory.CreateClient(),
            new
            {
                token = a.Token,
                decision = "approve",
                name = "Can",
                confirmed = true,
                organizationId = b.Owner.OrganizationId,
                quoteId = b.Quote.Id(),
                revisionNo = 5,
            }
        );
        injected.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await DecisionsInDbAsync(a.Owner, a.Quote.Id()))
            .ShouldHaveSingleItem()
            .RevisionNo.ShouldBe(0);
        (await DecisionsInDbAsync(b.Owner, b.Quote.Id())).ShouldBeEmpty();

        // Oturumlu bir kullanıcının kurumu da etkilemez.
        using var withSession = await b.Client.SendAsync(
            HttpMethod.Post,
            DecisionPath,
            b.Session,
            Approve(a.Token)
        );
        (await withSession.ReadElementAsync()).Text("outcome").ShouldBe("already_decided");
        (await DecisionsInDbAsync(b.Owner, b.Quote.Id())).ShouldBeEmpty();
    }

    [Fact]
    public async Task Other_org_quote_decisions_not_found()
    {
        var a = await SentWithLinkAsync("Karar Kurum A");
        using var da = a.Client;
        var b = await SentWithLinkAsync("Karar Kurum B");
        using var dbc = b.Client;
        _ = await DecideOkAsync(factory.CreateClient(), Approve(a.Token));

        using var other = await b.Client.SendAsync(
            HttpMethod.Get,
            DecisionsPath(a.Quote.Id()),
            b.Session
        );
        var missing = await b.Client.SendAsync(
            HttpMethod.Get,
            DecisionsPath(Guid.NewGuid()),
            b.Session
        );
        (await other.NotFoundBodyAsync()).ShouldBe(await missing.NotFoundBodyAsync());

        using var anonymous = await factory.CreateClient().GetAsync(DecisionsPath(a.Quote.Id()));
        anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        // Başka kurumun listesinde karar türü görünmez; kendi listesinde görünür.
        using var listB = await b.Client.SendAsync(HttpMethod.Get, "/api/quotes", b.Session);
        (await listB.Content.ReadAsStringAsync()).ShouldNotContain("approved");
    }

    [Fact]
    public async Task Logs_errors_and_event_log_hold_no_name_reason_or_token()
    {
        var s = await SentWithLinkAsync("Karar KVKK");
        using var disposeClient = s.Client;
        var name = $"Gizli Ad {CustomerRequests.NewToken()}";
        var reason = $"Gizli gerekçe {CustomerRequests.NewToken()}";
        var logsBefore = factory.CapturedLogs.Count;
        var anonymous = factory.CreateClient();
        var errorBodies = new List<string>();

        foreach (
            var bad in new object[]
            {
                new
                {
                    token = s.Token,
                    decision = "reject",
                    name,
                    reason = reason + new string('x', 500),
                    confirmed = true,
                },
                new
                {
                    token = s.Token,
                    decision = "reject",
                    name = name + "\n" + new string('y', 100),
                    reason,
                    confirmed = false,
                },
                Reject(s.Token + "x", reason, name),
            }
        )
        {
            using var response = await DecideAsync(anonymous, bad);
            response.IsSuccessStatusCode.ShouldBeFalse();
            errorBodies.Add(await response.Content.ReadAsStringAsync());
        }

        _ = await DecideOkAsync(anonymous, Reject(s.Token, reason, name));

        // Review 1 I-4: veritabanının reddettiği yollar da (tekil indeks çakışması; ekleme öncesi teklif denetimi SCQ01)
        // loglara ad, gerekçe ya da bağlantı bırakmaz.
        var conflict = await SentWithLinkAsync("Karar KVKK Çakışma");
        using var disposeConflict = conflict.Client;
        var burst = await Task.WhenAll(
            Enumerable
                .Range(0, 6)
                .Select(_ =>
                    DecideAsync(factory.CreateClient(), Reject(conflict.Token, reason, name))
                )
        );
        foreach (var response in burst)
        {
            using (response)
            {
                response.StatusCode.ShouldBe(HttpStatusCode.OK);
            }
        }

        var racing = await SentWithLinkAsync("Karar KVKK Yarış");
        using var disposeRacing = racing.Client;
        await using (var connection = await OpenAsync(racing.Owner))
        {
            await using var transaction = await connection.BeginTransactionAsync();
            await using (
                var update = new NpgsqlCommand(
                    "UPDATE quotes SET status = 'Revised' WHERE id = @id",
                    connection,
                    transaction
                )
            )
            {
                update.Parameters.AddWithValue("id", racing.Quote.Id());
                await update.ExecuteNonQueryAsync();
            }

            var pending = DecideAsync(factory.CreateClient(), Reject(racing.Token, reason, name));
            await Task.Delay(TimeSpan.FromMilliseconds(300));
            await transaction.CommitAsync();
            using var response = await pending;
            (await response.ReadElementAsync()).Text("outcome").ShouldBe("not_open");
        }

        var logs = factory.CapturedLogs.Skip(logsBefore).ToList();
        foreach (
            var secret in new[]
            {
                name,
                reason,
                s.Token,
                QuoteShareLink.Hash(s.Token),
                conflict.Token,
                QuoteShareLink.Hash(conflict.Token),
                racing.Token,
                QuoteShareLink.Hash(racing.Token),
            }
        )
        {
            logs.ShouldNotContain(line => line.Contains(secret, StringComparison.Ordinal));
            errorBodies.ShouldNotContain(body => body.Contains(secret, StringComparison.Ordinal));
        }

        var events = await DecisionEventsAsync(s.Owner, s.Quote.Id());
        var entry = events.ShouldHaveSingleItem();
        JsonSerializer.Serialize(entry).ShouldNotContain("Gizli");
    }

    // Spec 0030 Req 1 (review 1 I-5): teklifin geçerlilik tarihi geçmiş olsa da karar alınır.
    [Fact]
    public async Task Decision_accepted_after_quote_validity_date()
    {
        var client = factory.CreateClient();
        using var disposeClient = client;
        var owner = await factory.AddTenantAsync(
            $"Karar Geçerlilik {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        var session = await client.TokenForAsync(factory, owner);
        var customer = (
            await client.CreateCustomerOkAsync(session, new { title = "Geç Onay Ltd." })
        ).Id();
        var today = factory.Today();
        var draft = await client.CreateQuoteOkAsync(
            session,
            QuoteRequests
                .RequiredBody(customer, "Süresi geçmiş teklif", "10.000")
                .With("quoteDate", today.AddDays(-40).Iso())
                .With("validUntil", today.AddDays(-10).Iso())
        );
        var sent = await client.TransitionOkAsync(session, draft, "sent", today.AddDays(-39));
        var token = (await QuoteShareLinkTests.CreateLinkOkAsync(client, session, sent.Id())).Text(
            "token"
        );

        var result = await DecideOkAsync(factory.CreateClient(), Approve(token));

        result.Text("outcome").ShouldBe("recorded");
        result.GetProperty("page").GetProperty("decision").Text("kind").ShouldBe("approved");
    }

    [Fact]
    public async Task Decision_responds_under_two_seconds()
    {
        var s = await SentWithLinkAsync("Karar Hız");
        using var disposeClient = s.Client;
        var anonymous = factory.CreateClient();

        var watch = Stopwatch.StartNew();
        _ = await DecideOkAsync(anonymous, Approve(s.Token));
        watch.Stop();

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(2));
    }
}
