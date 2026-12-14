using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>Spec 0006 — AC-7: son değişiklik sırası, 50'lik sayfa, Türkçe katlamalı arama, müşteri süzgeci.</summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuoteListTests(ApiFactory factory)
{
    /// <summary>
    /// Spec 0030 AC-7: GÖNDERİLDİ teklifin geçerli sürümüne müşteri kararı verilince listede karar türü görünür (ad
    /// yok); teklif kapanınca ya da revize edilince görünmez.
    /// </summary>
    [Fact]
    public async Task Open_quote_lists_customer_decision_closed_does_not()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Karar Liste {token}");
        var today = factory.Today();
        var approved = await client.SentAsync(owner, customerId, $"Onaylı {token}", today, today);
        var rejected = await client.SentAsync(
            owner,
            customerId,
            $"Reddedilen {token}",
            today,
            today
        );
        var waiting = await client.SentAsync(owner, customerId, $"Bekleyen {token}", today, today);
        var anonymous = factory.CreateClient();
        foreach (var (quote, decision) in new[] { (approved, "approve"), (rejected, "reject") })
        {
            var link = (
                await QuoteShareLinkTests.CreateLinkOkAsync(client, owner, quote.Id())
            ).Text("token");
            using var response = await anonymous.PostAsJsonAsync(
                "/api/shared-quotes/decision",
                new
                {
                    token = link,
                    decision,
                    name = "Liste Kişisi",
                    confirmed = true,
                }
            );
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        Dictionary<Guid, JsonElement> Items(JsonElement page) =>
            page.Items().ToDictionary(item => item.Id());

        var list = Items(await client.ListQuotesOkAsync(owner, customerId: customerId));
        list[approved.Id()].Text("customerDecision").ShouldBe("approved");
        list[rejected.Id()].Text("customerDecision").ShouldBe("rejected");
        list[waiting.Id()].Has("customerDecision").ShouldBeFalse();
        (await client.ListQuotesOkAsync(owner, customerId: customerId))
            .GetRawText()
            .ShouldNotContain("Liste Kişisi");

        var lost = await client.GetQuoteOkAsync(owner, rejected.Id());
        _ = await client.TransitionOkAsync(owner, lost, "lost", today, "price");
        _ = await client.OpenRevisionOkAsync(
            owner,
            await client.GetQuoteOkAsync(owner, approved.Id()),
            today
        );

        var after = Items(await client.ListQuotesOkAsync(owner, customerId: customerId));
        after[rejected.Id()].Has("customerDecision").ShouldBeFalse();
        after[approved.Id()].Has("customerDecision").ShouldBeFalse();
    }

    [Fact]
    public async Task ListQuotes_LastChangedOrder_Paged()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Sayfa Müşteri {token}");

        // 51 teklif, saat donuk: son değişiklik anları eşit → numara azalan.
        var created = new List<Guid>();
        for (var i = 1; i <= 51; i++)
        {
            var quote = await client.CreateQuoteOkAsync(
                owner,
                QuoteRequests.RequiredBody(customerId, $"Sayfa {i:00} {token}")
            );
            created.Add(quote.Id());
        }

        var page1 = await client.ListQuotesOkAsync(owner, customerId: customerId);
        var page2 = await client.ListQuotesOkAsync(owner, customerId: customerId, page: 2);
        page1.Total().ShouldBe(51);
        page1.GetProperty("pageSize").GetInt32().ShouldBe(50);
        page1.GetProperty("page").GetInt32().ShouldBe(1);
        page1.Ids().ShouldBe(created.AsEnumerable().Reverse().Take(50));
        page2.Total().ShouldBe(51);
        page2.Ids().ShouldBe([created[0]]);
        (await client.ListQuotesOkAsync(owner, customerId: customerId, page: 3))
            .Items()
            .ShouldBeEmpty();

        // En eski teklif düzenlenince başa gelir; diğerleri numara azalan kalır.
        factory.Clock.Advance(TimeSpan.FromSeconds(1));
        var oldest = await client.GetQuoteOkAsync(owner, created[0]);
        await client.UpdateQuoteOkAsync(
            owner,
            created[0],
            QuoteRequests.UpdateBodyFrom(oldest).With("note", "Düzenlendi")
        );

        var reordered = await client.ListQuotesOkAsync(owner, customerId: customerId);
        reordered.Ids().ShouldBe(new[] { created[0] }.Concat(created.Skip(2).Reverse()));
        (await client.ListQuotesOkAsync(owner, customerId: customerId, page: 2))
            .Ids()
            .ShouldBe([created[1]]);
    }

    [Fact]
    public async Task ListQuotes_Search_FoldsTurkish()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Arama Kurumu {token}", UserRole.Sales);
        var session = await client.TokenForAsync(factory, tenant);
        var cinar = await client.CreateCustomerIdAsync(session, "Çınar Mimarlık");
        var other = await client.CreateCustomerIdAsync(session, "Defne Enerji Ltd.");
        var year = factory.Year();

        var cinar1 = await client.CreateQuoteOkAsync(
            session,
            QuoteRequests.RequiredBody(cinar, "Cephe aydınlatması")
        );
        var cinar2 = await client.CreateQuoteOkAsync(
            session,
            QuoteRequests.RequiredBody(cinar, "Ofis tesisatı")
        );
        var izolasyon = await client.CreateQuoteOkAsync(
            session,
            QuoteRequests.RequiredBody(other, "Çatı İzolasyonu ve Işıklık")
        );

        foreach (var search in new[] { "cinar", "ÇINAR", "  çınar   mimarlık ", "CINAR MIMARLIK" })
        {
            var found = await client.ListQuotesOkAsync(session, search: search);
            found.Ids().ShouldBe([cinar2.Id(), cinar1.Id()], $"arama: {search}");
            found.Items().ShouldAllBe(q => q.Text("customerTitle") == "Çınar Mimarlık");
        }

        foreach (var search in new[] { $"tkf-{year}-00", $"TKF-{year}-00", $"Tkf-{year}" })
        {
            var found = await client.ListQuotesOkAsync(session, search: search);
            found
                .Numbers()
                .ShouldBe(
                    [$"TKF-{year}-003", $"TKF-{year}-002", $"TKF-{year}-001"],
                    $"arama: {search}"
                );
        }

        (await client.ListQuotesOkAsync(session, search: $"tkf-{year}-002"))
            .Ids()
            .ShouldBe([cinar2.Id()]);

        foreach (var search in new[] { "cati izolasyonu", "ÇATI İZOLASYONU", "isiklik", "IŞIKLIK" })
        {
            (await client.ListQuotesOkAsync(session, search: search))
                .Ids()
                .ShouldBe([izolasyon.Id()], $"arama: {search}");
        }

        // LIKE özel karakterleri kaçışlıdır; eşleşmeyen arama boş döner.
        foreach (var search in new[] { "%", "_", "tesisat%", "yok-boyle-bir-sey" })
        {
            (await client.ListQuotesOkAsync(session, search: search)).Total().ShouldBe(0);
        }

        // Arama müşteri süzgeciyle birlikte.
        (await client.ListQuotesOkAsync(session, search: $"tkf-{year}", customerId: other))
            .Ids()
            .ShouldBe([izolasyon.Id()]);
    }

    [Fact]
    public async Task ListQuotes_CustomerFilter()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var viewer = await client.TokenForAsync(factory, factory.TenantAViewer);
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var first = await client.CreateCustomerIdAsync(owner, $"Süzgeç Bir {token}");
        var second = await client.CreateCustomerIdAsync(owner, $"Süzgeç İki {token}");
        var a = await client.CreateQuoteOkAsync(
            owner,
            QuoteRequests.RequiredBody(first, $"Bir-a {token}")
        );
        var b = await client.CreateQuoteOkAsync(
            owner,
            QuoteRequests.RequiredBody(second, $"İki-b {token}")
        );
        var c = await client.CreateQuoteOkAsync(
            owner,
            QuoteRequests.RequiredBody(first, $"Bir-c {token}")
        );

        var filtered = await client.ListQuotesOkAsync(viewer, customerId: first);
        filtered.Total().ShouldBe(2);
        filtered.Ids().ShouldBe([c.Id(), a.Id()]);
        filtered.Items().ShouldAllBe(q => q.GetProperty("customerId").GetGuid() == first);
        (await client.ListQuotesOkAsync(viewer, customerId: second)).Ids().ShouldBe([b.Id()]);

        // Süzgeç kaldırılınca hepsi.
        (await client.ListQuotesOkAsync(viewer, search: token))
            .Ids()
            .ShouldBe([c.Id(), b.Id(), a.Id()]);

        // Teklifi olmayan ya da bilinmeyen müşteri: boş liste.
        var empty = await client.CreateCustomerIdAsync(owner, $"Süzgeç Boş {token}");
        (await client.ListQuotesOkAsync(viewer, customerId: empty)).Total().ShouldBe(0);
        (await client.ListQuotesOkAsync(viewer, customerId: Guid.CreateVersion7()))
            .Total()
            .ShouldBe(0);
    }
}
