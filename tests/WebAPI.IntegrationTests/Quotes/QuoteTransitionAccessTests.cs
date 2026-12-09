using System.Net;
using System.Text.Json;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0007 — AC-10 (Finans ve Görüntüleyici geçiş yapamaz) ve AC-11 (kiracı izolasyonu: geçiş, geçmiş,
/// özet; oturumsuz ya da süresi dolmuş oturum).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuoteTransitionAccessTests(ApiFactory factory)
{
    [Theory]
    [InlineData("finance", "sent")]
    [InlineData("finance", "lost")]
    [InlineData("finance", "abandoned")]
    [InlineData("viewer", "sent")]
    [InlineData("viewer", "lost")]
    [InlineData("viewer", "abandoned")]
    public async Task TransitionQuote_FinanceAndViewer_Forbidden(string role, string target)
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Rol Müşteri {token}");
        var today = factory.Today();
        var draft = await client.DraftAsync(owner, customerId, $"Rol T {token}", today);
        var sent = await client.SentAsync(owner, customerId, $"Rol G {token}", today, today);
        var user = role == "finance" ? factory.TenantAFinance : factory.TenantAViewer;
        var session = await client.TokenForAsync(factory, user);
        var eventsBefore = await factory.EventCountAsync(factory.TenantA);

        foreach (var quote in new[] { draft, sent })
        {
            using var response = await client.TransitionQuoteAsync(
                session,
                quote.Id(),
                QuoteTransitionRequests.TransitionBody(
                    target,
                    today,
                    quote.Version(),
                    "price",
                    "Yetkisiz not"
                )
            );
            await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
            (await client.GetQuoteOkAsync(owner, quote.Id()))
                .GetRawText()
                .ShouldBe(quote.GetRawText());
        }

        (await factory.EventCountAsync(factory.TenantA)).ShouldBe(eventsBefore);

        // Bu roller okuyabilir: teklif, geçmiş ve özet.
        (await client.GetQuoteOkAsync(session, sent.Id())).Text("status").ShouldBe("sent");
        (await client.HistoryOkAsync(session, sent.Id())).Length.ShouldBe(2);
        (await client.SummaryOkAsync(session, customerId))
            .GetProperty("openCount")
            .GetInt32()
            .ShouldBe(1);
    }

    [Fact]
    public async Task QuoteTransitions_OtherTenant_NotFound()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenantB = await client.TokenForAsync(factory, factory.TenantB);
        var bCustomer = await client.CreateCustomerIdAsync(tenantB, $"Gizli B Müşteri {token}");
        var today = factory.Today();
        var bDraft = await client.DraftAsync(tenantB, bCustomer, $"Gizli B taslak {token}", today);
        var bSent = await client.SentAsync(
            tenantB,
            bCustomer,
            $"Gizli B gönderilen {token}",
            today,
            today
        );
        var bEvents = await factory.EventCountAsync(factory.TenantB);
        var tenantA = await client.TokenForAsync(factory, factory.TenantA);
        var randomId = Guid.CreateVersion7();
        var notFound = await (await client.GetHistoryAsync(tenantA, randomId)).NotFoundBodyAsync();

        foreach (
            var (quote, target) in new[]
            {
                (bDraft, "sent"),
                (bDraft, "abandoned"),
                (bSent, "lost"),
                (bSent, "abandoned"),
                (bDraft, "won"),
                (bSent, "sent"),
            }
        )
        {
            var body = QuoteTransitionRequests.TransitionBody(
                target,
                today,
                quote.Version(),
                "price"
            );
            (
                await (
                    await client.TransitionQuoteAsync(tenantA, quote.Id(), body)
                ).NotFoundBodyAsync()
            ).ShouldBe(notFound);
            (
                await (
                    await client.TransitionQuoteAsync(tenantA, randomId, body)
                ).NotFoundBodyAsync()
            ).ShouldBe(notFound);
        }

        foreach (var quote in new[] { bDraft, bSent })
        {
            (
                await (await client.GetHistoryAsync(tenantA, quote.Id())).NotFoundBodyAsync()
            ).ShouldBe(notFound);
        }

        // A'nın özeti ve durum süzgeci B'nin teklifini görmez.
        (await client.SummaryOkAsync(tenantA, bCustomer))
            .GetProperty("openCount")
            .GetInt32()
            .ShouldBe(0);
        (await client.ListByStatusOkAsync(tenantA, "open", search: token)).Total().ShouldBe(0);

        // B'nin verisi değişmedi.
        (await client.GetQuoteOkAsync(tenantB, bDraft.Id()))
            .GetRawText()
            .ShouldBe(bDraft.GetRawText());
        (await client.GetQuoteOkAsync(tenantB, bSent.Id()))
            .GetRawText()
            .ShouldBe(bSent.GetRawText());
        (await factory.EventCountAsync(factory.TenantB)).ShouldBe(bEvents);
        (await client.HistoryOkAsync(tenantB, bSent.Id())).Length.ShouldBe(2);
    }

    [Fact]
    public async Task QuoteSummary_OwnTenantOnly()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var x = await factory.AddTenantAsync($"Özet X {token}", UserRole.Owner);
        var y = await factory.AddTenantAsync($"Özet Y {token}", UserRole.Owner);
        var xSession = await client.TokenForAsync(factory, x);
        var ySession = await client.TokenForAsync(factory, y);
        var today = factory.Today();
        var xCustomer = await client.CreateCustomerIdAsync(xSession, "Ortak Unvan Ltd.");
        var yCustomer = await client.CreateCustomerIdAsync(ySession, "Ortak Unvan Ltd.");
        _ = await client.SentAsync(
            xSession,
            xCustomer,
            "X açık",
            today.AddDays(-2),
            today.AddDays(-2),
            "100"
        );
        _ = await client.SentAsync(
            ySession,
            yCustomer,
            "Y açık",
            today.AddDays(-9),
            today.AddDays(-9),
            "900.000"
        );
        _ = await client.SentAsync(ySession, yCustomer, "Y açık 2", today, today, "1");

        var xSummary = await client.SummaryOkAsync(xSession);
        xSummary.Text("openTotal").ShouldBe("100.00");
        xSummary.GetProperty("openCount").GetInt32().ShouldBe(1);
        xSummary.GetProperty("averageAgeDays").GetInt32().ShouldBe(2);
        var ySummary = await client.SummaryOkAsync(ySession);
        ySummary.Text("openTotal").ShouldBe("900001.00");
        ySummary.GetProperty("openCount").GetInt32().ShouldBe(2);

        // Başka kurumun müşteri kimliğiyle süzmek veri getirmez.
        var foreign = await client.SummaryOkAsync(xSession, yCustomer);
        foreign.Text("openTotal").ShouldBe("0.00");
        foreign.GetProperty("openCount").GetInt32().ShouldBe(0);
        foreign.Has("averageAgeDays").ShouldBeFalse();
    }

    [Fact]
    public async Task QuoteTransitions_NoOrExpiredToken_Unauthorized()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Oturumsuz Müşteri {token}");
        var today = factory.Today();
        var draft = await client.DraftAsync(owner, customerId, $"Oturumsuz {token}", today);
        var sent = await client.SentAsync(owner, customerId, $"Oturumsuz G {token}", today, today);

        foreach (var session in new string?[] { null, "gecersiz.token.degeri" })
        {
            await ShouldBeUnauthenticatedAsync(client, session, draft, sent, customerId, token);
        }

        factory.Clock.Advance(TimeSpan.FromMinutes(15));
        await ShouldBeUnauthenticatedAsync(client, owner, draft, sent, customerId, token);

        var fresh = await client.TokenForAsync(factory, factory.TenantA);
        (await client.GetQuoteOkAsync(fresh, draft.Id())).GetRawText().ShouldBe(draft.GetRawText());
        (await client.GetQuoteOkAsync(fresh, sent.Id())).GetRawText().ShouldBe(sent.GetRawText());
        (await client.HistoryOkAsync(fresh, draft.Id())).Length.ShouldBe(1);
        (await client.HistoryOkAsync(fresh, sent.Id())).Length.ShouldBe(2);
    }

    private static async Task ShouldBeUnauthenticatedAsync(
        HttpClient client,
        string? session,
        JsonElement draft,
        JsonElement sent,
        Guid customerId,
        string token
    )
    {
        var requests = new Func<Task<HttpResponseMessage>>[]
        {
            () =>
                client.TransitionQuoteAsync(
                    session,
                    draft.Id(),
                    QuoteTransitionRequests.TransitionBody(
                        "sent",
                        draft.QuoteDate(),
                        draft.Version()
                    )
                ),
            () =>
                client.TransitionQuoteAsync(
                    session,
                    sent.Id(),
                    QuoteTransitionRequests.TransitionBody(
                        "lost",
                        sent.QuoteDate(),
                        sent.Version(),
                        "other",
                        $"Oturumsuz not {token}"
                    )
                ),
            () =>
                client.TransitionQuoteAsync(
                    session,
                    draft.Id(),
                    QuoteTransitionRequests.TransitionBody(
                        "abandoned",
                        draft.QuoteDate(),
                        draft.Version()
                    )
                ),
            () => client.GetHistoryAsync(session, sent.Id()),
            () => client.GetSummaryAsync(session, customerId),
            () => client.ListByStatusAsync(session, "open"),
        };
        foreach (var send in requests)
        {
            using var response = await send();
            var body = await response.Content.ReadAsStringAsync();
            await response.ShouldBeProblemAsync(
                HttpStatusCode.Unauthorized,
                "auth.unauthenticated"
            );
            body.ShouldNotContain(token);
        }
    }
}
