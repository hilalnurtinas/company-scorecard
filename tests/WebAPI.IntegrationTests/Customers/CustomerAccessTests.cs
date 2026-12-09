using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Customers;

/// <summary>Spec 0005 — AC-7 (roller) ve AC-8 (kiracı izolasyonu, oturum).</summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class CustomerAccessTests(ApiFactory factory)
{
    [Theory]
    [InlineData("finance", "create")]
    [InlineData("finance", "update")]
    [InlineData("viewer", "create")]
    [InlineData("viewer", "update")]
    public async Task CustomerWrites_FinanceAndViewer_Forbidden(string role, string operation)
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var existing = await client.CreateCustomerOkAsync(
            owner,
            new { title = $"Yetki Kart {token}", contactName = "Değişmez Kişi" }
        );
        var user = role switch
        {
            "finance" => factory.TenantAFinance,
            "viewer" => factory.TenantAViewer,
            _ => throw new ArgumentOutOfRangeException(nameof(role)),
        };
        var session = await client.TokenForAsync(factory, user);

        using var response = operation switch
        {
            "create" => await client.CreateCustomerAsync(
                session,
                new { title = $"Yasak Yeni {token}" }
            ),
            "update" => await client.UpdateCustomerAsync(
                session,
                existing.Id(),
                new
                {
                    title = $"Yasak Değişiklik {token}",
                    contactName = "Yasak Kişi",
                    version = existing.Version(),
                }
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(operation)),
        };

        await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
        var page = await client.ListCustomersOkAsync(owner, search: token);
        page.Titles().ShouldBe([$"Yetki Kart {token}"]);
        var stored = await client.GetCustomerOkAsync(owner, existing.Id());
        stored.OptionalString("contactName").ShouldBe("Değişmez Kişi");
        stored.Version().ShouldBe(existing.Version());
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("sales")]
    [InlineData("finance")]
    [InlineData("viewer")]
    public async Task CustomerReads_AllRoles_Ok(string role)
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var existing = await client.CreateCustomerOkAsync(
            owner,
            new
            {
                title = $"Okuma Kart {token}",
                contactName = "Okunan Kişi",
                tags = new[] { "okuma" },
            }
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

        var page = await client.ListCustomersOkAsync(session, search: token);
        var card = await client.GetCustomerOkAsync(session, existing.Id());

        page.Total().ShouldBe(1);
        page.Titles().ShouldBe([$"Okuma Kart {token}"]);
        card.Id().ShouldBe(existing.Id());
        card.OptionalString("contactName").ShouldBe("Okunan Kişi");
        card.Tags().ShouldBe(["okuma"]);
        card.Version().ShouldBe(existing.Version());
        (await client.ListCustomersOkAsync(session)).Total().ShouldBeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public async Task Customers_OtherTenant_NotFound()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenantB = await client.TokenForAsync(factory, factory.TenantB);
        var secret = await client.CreateCustomerOkAsync(
            tenantB,
            new
            {
                title = $"Gizli B Kartı {token}",
                contactName = $"B Kişisi {token}",
                tags = new[] { $"b-etiket-{token}" },
            }
        );
        var tenantA = await client.TokenForAsync(factory, factory.TenantA);

        // Liste: A'nın tüm sayfalarında B'nin kartı yok.
        for (var page = 1; ; page++)
        {
            var result = await client.ListCustomersOkAsync(tenantA, page: page);
            var ids = result.GetProperty("items").EnumerateArray().Select(c => c.Id()).ToList();
            ids.ShouldNotContain(secret.Id());
            if (ids.Count == 0)
            {
                break;
            }
        }

        // Arama: unvan, yetkili ve etiketle bulunmaz.
        foreach (var search in new[] { token, $"gizli b kartı {token}", $"b-etiket-{token}" })
        {
            var found = await client.ListCustomersOkAsync(tenantA, search: search);
            found.Total().ShouldBe(0);
        }

        // Kimlikle okuma ve düzenleme: rastgele kimlikle aynı yanıt.
        var randomId = Guid.CreateVersion7();
        var getOther = await NotFoundBodyAsync(await client.GetCustomerAsync(tenantA, secret.Id()));
        var getRandom = await NotFoundBodyAsync(await client.GetCustomerAsync(tenantA, randomId));
        getOther.ShouldBe(getRandom);

        object Change(uint version) =>
            new
            {
                title = $"A'nın Değişikliği {token}",
                contactName = "A Kişisi",
                version,
            };
        var putOther = await NotFoundBodyAsync(
            await client.UpdateCustomerAsync(tenantA, secret.Id(), Change(secret.Version()))
        );
        var putRandom = await NotFoundBodyAsync(
            await client.UpdateCustomerAsync(tenantA, randomId, Change(secret.Version()))
        );
        putOther.ShouldBe(putRandom);
        putOther.ShouldBe(getOther);

        // B'nin verisi değişmedi.
        var stored = await client.GetCustomerOkAsync(tenantB, secret.Id());
        stored.GetProperty("title").GetString().ShouldBe($"Gizli B Kartı {token}");
        stored.OptionalString("contactName").ShouldBe($"B Kişisi {token}");
        stored.Version().ShouldBe(secret.Version());
        (await client.ListCustomersOkAsync(tenantA, search: "A'nın Değişikliği " + token))
            .Total()
            .ShouldBe(0);
    }

    [Fact]
    public async Task Customers_NoOrExpiredToken_Unauthorized()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var existing = await client.CreateCustomerOkAsync(
            owner,
            new { title = $"Oturum Kart {token}", contactName = $"Oturum Kişisi {token}" }
        );

        foreach (var session in new string?[] { null, "gecersiz.token.degeri" })
        {
            await ShouldBeUnauthenticatedAsync(client, session, existing, token);
        }

        factory.Clock.Advance(TimeSpan.FromMinutes(15));
        await ShouldBeUnauthenticatedAsync(client, owner, existing, token);

        var fresh = await client.TokenForAsync(factory, factory.TenantA);
        var stored = await client.GetCustomerOkAsync(fresh, existing.Id());
        stored.GetProperty("title").GetString().ShouldBe($"Oturum Kart {token}");
        stored.Version().ShouldBe(existing.Version());
        (await client.ListCustomersOkAsync(fresh, search: token)).Total().ShouldBe(1);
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
            () => client.ListCustomersAsync(session, search: token),
            () => client.GetCustomerAsync(session, existing.Id()),
            () => client.CreateCustomerAsync(session, new { title = $"Oturumsuz {token}" }),
            () =>
                client.UpdateCustomerAsync(
                    session,
                    existing.Id(),
                    new { title = $"Oturumsuz {token}", version = existing.Version() }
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

    /// <summary>404 gövdesi, istek başına değişen <c>traceId</c> çıkarılarak.</summary>
    private static async Task<string> NotFoundBodyAsync(HttpResponseMessage response)
    {
        using (response)
        {
            await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
            var json = JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
            json.Remove("traceId");
            return json.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
        }
    }
}
