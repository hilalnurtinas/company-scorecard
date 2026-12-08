using System.Net;
using System.Text.Json;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>Spec 0006 — AC-8 (roller) ve AC-9 (kiracı izolasyonu, oturum).</summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuoteAccessTests(ApiFactory factory)
{
    [Theory]
    [InlineData("finance", "create")]
    [InlineData("finance", "update")]
    [InlineData("viewer", "create")]
    [InlineData("viewer", "update")]
    public async Task QuoteWrites_FinanceAndViewer_Forbidden(string role, string operation)
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Yetki Müşteri {token}");
        var existing = await client.CreateQuoteOkAsync(
            owner,
            QuoteRequests.RequiredBody(customerId, $"Yetki {token}", "100").With("note", "Değişmez")
        );
        var before = await client.ListQuotesOkAsync(owner);
        var user = role switch
        {
            "finance" => factory.TenantAFinance,
            "viewer" => factory.TenantAViewer,
            _ => throw new ArgumentOutOfRangeException(nameof(role)),
        };
        var session = await client.TokenForAsync(factory, user);

        using var response = operation switch
        {
            "create" => await client.CreateQuoteAsync(
                session,
                QuoteRequests.RequiredBody(customerId, $"Yasak yeni {token}")
            ),
            "update" => await client.UpdateQuoteAsync(
                session,
                existing.Id(),
                QuoteRequests
                    .UpdateBodyFrom(existing)
                    .With("subject", $"Yasak değişiklik {token}")
                    .With("amount", "999")
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(operation)),
        };

        await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
        var after = await client.ListQuotesOkAsync(owner);
        after.Total().ShouldBe(before.Total());
        (await client.ListQuotesOkAsync(owner, search: token)).Ids().ShouldBe([existing.Id()]);
        var stored = await client.GetQuoteOkAsync(owner, existing.Id());
        stored.GetRawText().ShouldBe(existing.GetRawText());
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("sales")]
    [InlineData("finance")]
    [InlineData("viewer")]
    public async Task QuoteReads_AllRoles_Ok(string role)
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Okuma Müşteri {token}");
        var existing = await client.CreateQuoteOkAsync(
            owner,
            QuoteRequests
                .RequiredBody(customerId, $"Okuma {token}", "2.500,75")
                .With("note", "Okunan not")
        );
        var user = role switch
        {
            "owner" => factory.TenantA,
            "sales" => factory.TenantASales,
            "finance" => factory.TenantAFinance,
            "viewer" => factory.TenantAViewer,
            _ => throw new ArgumentOutOfRangeException(nameof(role)),
        };
        var session = await client.TokenForAsync(factory, user);

        var page = await client.ListQuotesOkAsync(session, search: token);
        page.Total().ShouldBe(1);
        page.Items()[0].GetRawText().ShouldBe(existing.GetRawText());
        (await client.ListQuotesOkAsync(session, customerId: customerId))
            .Ids()
            .ShouldBe([existing.Id()]);
        var quote = await client.GetQuoteOkAsync(session, existing.Id());
        quote.GetRawText().ShouldBe(existing.GetRawText());
        quote.Text("note").ShouldBe("Okunan not");
        quote.Text("amount").ShouldBe("2500.75");

        // Sorumlu listesi: Sahip ve Satış, ada göre Türkçe sıra; yalnız kimlik ve ad (e-posta yok).
        using var response = await client.ListAssigneesAsync(session);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        var assignees = JsonDocument.Parse(body).RootElement.EnumerateArray().ToList();
        assignees.ShouldAllBe(a =>
            a.EnumerateObject().Select(p => p.Name).SequenceEqual(new[] { "id", "name" })
        );
        var names = assignees.Select(a => a.Text("name")).ToList();
        names.ShouldContain(factory.TenantA.UserName);
        names.ShouldContain(factory.TenantASales.UserName);
        names.ShouldNotContain(factory.TenantAFinance.UserName);
        names.ShouldNotContain(factory.TenantAViewer.UserName);
        names.ShouldNotContain(factory.TenantB.UserName);
        var turkish = StringComparer.Create(
            System.Globalization.CultureInfo.GetCultureInfo("tr-TR"),
            ignoreCase: false
        );
        names.ShouldBe(names.Order(turkish).ToList());
        assignees
            .Single(a => a.Text("name") == factory.TenantASales.UserName)
            .Id()
            .ShouldBe(factory.TenantASales.UserId);
        body.ShouldNotContain("@");
    }

    [Fact]
    public async Task Quotes_OtherTenant_NotFound()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenantB = await client.TokenForAsync(factory, factory.TenantB);
        var bCustomer = await client.CreateCustomerIdAsync(tenantB, $"Gizli B Müşteri {token}");
        var secret = await client.CreateQuoteOkAsync(
            tenantB,
            QuoteRequests
                .RequiredBody(bCustomer, $"Gizli B teklifi {token}", "77.777,77")
                .With("note", $"B notu {token}")
        );
        var tenantA = await client.TokenForAsync(factory, factory.TenantA);

        // Liste: A'nın tüm sayfalarında B'nin teklifi yok.
        for (var page = 1; ; page++)
        {
            var result = await client.ListQuotesOkAsync(tenantA, page: page);
            result.Ids().ShouldNotContain(secret.Id());
            if (result.Items().Length == 0)
            {
                break;
            }
        }

        // Arama: konu, müşteri ve numarayla bulunmaz; B'nin müşterisine süzülemez.
        foreach (
            var search in new[] { token, $"gizli b teklifi {token}", $"gizli b müşteri {token}" }
        )
        {
            (await client.ListQuotesOkAsync(tenantA, search: search)).Total().ShouldBe(0);
        }

        (await client.ListQuotesOkAsync(tenantA, search: secret.Number()))
            .Ids()
            .ShouldNotContain(secret.Id());
        (await client.ListQuotesOkAsync(tenantA, customerId: bCustomer)).Total().ShouldBe(0);

        // Kimlikle okuma ve düzenleme: rastgele kimlikle aynı yanıt.
        var randomId = Guid.CreateVersion7();
        var getOther = await (await client.GetQuoteAsync(tenantA, secret.Id())).NotFoundBodyAsync();
        var getRandom = await (await client.GetQuoteAsync(tenantA, randomId)).NotFoundBodyAsync();
        getOther.ShouldBe(getRandom);

        var aCustomer = await client.CreateCustomerIdAsync(tenantA, $"A Müşteri {token}");
        var change = QuoteRequests
            .UpdateBodyFrom(secret)
            .With("customerId", aCustomer)
            .With("assigneeId", factory.TenantA.UserId)
            .With("subject", $"A'nın değişikliği {token}");
        var putOther = await (
            await client.UpdateQuoteAsync(tenantA, secret.Id(), change)
        ).NotFoundBodyAsync();
        var putRandom = await (
            await client.UpdateQuoteAsync(tenantA, randomId, change)
        ).NotFoundBodyAsync();
        putOther.ShouldBe(putRandom);
        putOther.ShouldBe(getOther);

        // Sorumlu listesinde B'nin kullanıcısı yok.
        using (var assignees = await client.ListAssigneesAsync(tenantA))
        {
            (await assignees.ReadElementAsync())
                .EnumerateArray()
                .Select(a => a.Id())
                .ShouldNotContain(factory.TenantB.UserId);
        }

        // B'nin verisi değişmedi.
        var stored = await client.GetQuoteOkAsync(tenantB, secret.Id());
        stored.GetRawText().ShouldBe(secret.GetRawText());
        (await client.ListQuotesOkAsync(tenantA, search: $"A'nın değişikliği {token}"))
            .Total()
            .ShouldBe(0);
    }

    [Fact]
    public async Task CreateQuote_OtherTenantCustomerOrAssignee_NotFound()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenantB = await client.TokenForAsync(factory, factory.TenantB);
        var bCustomer = await client.CreateCustomerIdAsync(tenantB, $"B Müşterisi {token}");
        var bQuote = await client.CreateQuoteOkAsync(
            tenantB,
            QuoteRequests.RequiredBody(bCustomer, $"B teklifi {token}")
        );
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var aCustomer = await client.CreateCustomerIdAsync(owner, $"A Müşterisi {token}");
        var aQuote = await client.CreateQuoteOkAsync(
            owner,
            QuoteRequests.RequiredBody(aCustomer, $"A teklifi {token}")
        );
        var notFound = await (
            await client.GetQuoteAsync(owner, Guid.CreateVersion7())
        ).NotFoundBodyAsync();

        var attempts = new Func<Task<HttpResponseMessage>>[]
        {
            () =>
                client.CreateQuoteAsync(
                    owner,
                    QuoteRequests.RequiredBody(bCustomer, $"B müşterili {token}")
                ),
            () =>
                client.CreateQuoteAsync(
                    owner,
                    QuoteRequests
                        .RequiredBody(aCustomer, $"B sorumlulu {token}")
                        .With("assigneeId", factory.TenantB.UserId)
                ),
            () =>
                client.CreateQuoteAsync(
                    owner,
                    QuoteRequests
                        .RequiredBody(aCustomer, $"Rastgele sorumlu {token}")
                        .With("assigneeId", Guid.CreateVersion7())
                ),
            () =>
                client.UpdateQuoteAsync(
                    owner,
                    aQuote.Id(),
                    QuoteRequests.UpdateBodyFrom(aQuote).With("customerId", bCustomer)
                ),
            () =>
                client.UpdateQuoteAsync(
                    owner,
                    aQuote.Id(),
                    QuoteRequests.UpdateBodyFrom(aQuote).With("assigneeId", factory.TenantB.UserId)
                ),
        };
        foreach (var attempt in attempts)
        {
            (await (await attempt()).NotFoundBodyAsync()).ShouldBe(notFound);
        }

        // Hiçbir şey yazılmadı: A'da yalnız kendi teklifi, değişmeden; B'ninki de değişmeden.
        (await client.ListQuotesOkAsync(owner, search: token)).Ids().ShouldBe([aQuote.Id()]);
        (await client.GetQuoteOkAsync(owner, aQuote.Id()))
            .GetRawText()
            .ShouldBe(aQuote.GetRawText());
        (await client.ListQuotesOkAsync(tenantB, search: token)).Ids().ShouldBe([bQuote.Id()]);
        (await client.GetQuoteOkAsync(tenantB, bQuote.Id()))
            .GetRawText()
            .ShouldBe(bQuote.GetRawText());
    }

    [Fact]
    public async Task Quotes_NoOrExpiredToken_Unauthorized()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Oturum Müşteri {token}");
        var existing = await client.CreateQuoteOkAsync(
            owner,
            QuoteRequests.RequiredBody(customerId, $"Oturum {token}").With("note", $"Not {token}")
        );

        foreach (var session in new string?[] { null, "gecersiz.token.degeri" })
        {
            await ShouldBeUnauthenticatedAsync(client, session, existing, token);
        }

        factory.Clock.Advance(TimeSpan.FromMinutes(15));
        await ShouldBeUnauthenticatedAsync(client, owner, existing, token);

        var fresh = await client.TokenForAsync(factory, factory.TenantA);
        var stored = await client.GetQuoteOkAsync(fresh, existing.Id());
        stored.GetRawText().ShouldBe(existing.GetRawText());
        (await client.ListQuotesOkAsync(fresh, search: token)).Total().ShouldBe(1);
    }

    private static async Task ShouldBeUnauthenticatedAsync(
        HttpClient client,
        string? session,
        JsonElement existing,
        string token
    )
    {
        var requests = new Func<Task<HttpResponseMessage>>[]
        {
            () => client.ListQuotesAsync(session, search: token),
            () => client.GetQuoteAsync(session, existing.Id()),
            () => client.ListAssigneesAsync(session),
            () =>
                client.CreateQuoteAsync(
                    session,
                    QuoteRequests.RequiredBody(
                        existing.GetProperty("customerId").GetGuid(),
                        $"Oturumsuz {token}"
                    )
                ),
            () =>
                client.UpdateQuoteAsync(
                    session,
                    existing.Id(),
                    QuoteRequests.UpdateBodyFrom(existing).With("subject", $"Oturumsuz {token}")
                ),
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
