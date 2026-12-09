using System.Net;
using CompanyScorecard.Application.Features.Customers.Queries.ListCustomers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Customers;

/// <summary>Spec 0005 — AC-6: Türkçe alfabe sırası, 50'lik sayfa, toplam; Türkçe katlamalı arama.</summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class CustomerListTests(ApiFactory factory)
{
    /// <summary>
    /// Türkçe sırada C &lt; Ç ve I (ı) &lt; İ (i) ayrı harflerdir. "Cumhur" &lt; "Çam" ve "Ilık" &lt; "İbik"
    /// yalnız Türkçe harmanlamayla doğrudur (kök harmanlamada tersi), örnekler bu yüzden seçildi.
    /// </summary>
    [Fact]
    public async Task ListCustomers_TurkishOrder_Paged()
    {
        using var client = factory.CreateClient();
        var session = await client.TokenForAsync(factory, factory.TenantA);
        var token = CustomerRequests.NewToken();
        string[] expected =
        [
            $"Cevher {token}",
            $"Cumhur {token}",
            $"Çam {token}",
            $"Çınar {token}",
            $"Ilgaz {token}",
            $"Ilık {token}",
            $"İbik {token}",
            $"İnci {token}",
            .. Enumerable.Range(1, 42).Select(i => $"Kuzey {token} {i:D2}"),
            $"Zümrüt {token}",
        ];
        expected.Length.ShouldBe(51);

        // Sırayı oluşturma sırasından ayırmak için ters ve karışık sırada oluştur.
        foreach (var title in expected.Reverse().OrderBy(t => t.Length))
        {
            await client.CreateCustomerOkAsync(session, new { title, tags = new[] { token } });
        }

        var first = await client.ListCustomersOkAsync(session, search: token);
        var firstExplicit = await client.ListCustomersOkAsync(session, search: token, page: 1);
        var second = await client.ListCustomersOkAsync(session, search: token, page: 2);
        var third = await client.ListCustomersOkAsync(session, search: token, page: 3);

        foreach (var page in new[] { first, firstExplicit, second, third })
        {
            page.Total().ShouldBe(51);
            page.GetProperty("pageSize").GetInt32().ShouldBe(50);
        }

        first.GetProperty("page").GetInt32().ShouldBe(1);
        second.GetProperty("page").GetInt32().ShouldBe(2);
        first.Titles().ShouldBe(expected[..50]);
        firstExplicit.Titles().ShouldBe(expected[..50]);
        second.Titles().ShouldBe([expected[50]]);
        third.Titles().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task ListCustomers_PageBelowOne_RejectedWithFieldError(int page)
    {
        using var client = factory.CreateClient();
        var session = await client.TokenForAsync(factory, factory.TenantA);

        using var response = await client.ListCustomersAsync(session, page: page);

        var problem = await response.ShouldBeProblemAsync(
            HttpStatusCode.BadRequest,
            "request.validation_failed"
        );
        problem.GetProperty("errors").TryGetProperty("page", out var messages).ShouldBeTrue();
        messages[0].GetString().ShouldBe("Geçerli bir sayfa numarası girin.");
    }

    [Fact]
    public async Task ListCustomers_PageAboveMax_RejectedWithFieldError()
    {
        using var client = factory.CreateClient();
        var session = await client.TokenForAsync(factory, factory.TenantA);

        using var response = await client.ListCustomersAsync(
            session,
            page: ListCustomersQueryValidator.MaxPage + 1
        );

        var problem = await response.ShouldBeProblemAsync(
            HttpStatusCode.BadRequest,
            "request.validation_failed"
        );
        problem.GetProperty("errors").TryGetProperty("page", out var messages).ShouldBeTrue();
        messages[0].GetString().ShouldBe("Geçerli bir sayfa numarası girin.");
    }

    [Fact]
    public async Task ListCustomers_Search_FoldsTurkish()
    {
        using var client = factory.CreateClient();
        var session = await client.TokenForAsync(factory, factory.TenantASales);
        var token = CustomerRequests.NewToken();
        var cinar = await client.CreateCustomerOkAsync(
            session,
            new { title = $"Çınar Mimarlık {token}" }
        );
        var ilgaz = await client.CreateCustomerOkAsync(
            session,
            new { title = $"Ilgaz Yapı {token}" }
        );
        var byContact = await client.CreateCustomerOkAsync(
            session,
            new { title = $"Defne Enerji {token}", contactName = $"Gülşen Işıkoğlu {token}" }
        );
        var byTag = await client.CreateCustomerOkAsync(
            session,
            new { title = $"Lale Tekstil {token}", tags = new[] { $"Öncelikli-{token}" } }
        );
        var percent = await client.CreateCustomerOkAsync(
            session,
            new { title = $"Yüzde 100% {token}" }
        );

        async Task<Guid[]> SearchAsync(string search)
        {
            var page = await client.ListCustomersOkAsync(session, search: search);
            var ids = page.GetProperty("items").EnumerateArray().Select(c => c.Id()).ToArray();
            page.Total().ShouldBe(ids.Length);
            return ids;
        }

        (await SearchAsync($"cinar mimarlik {token}")).ShouldBe([cinar.Id()]);
        (await SearchAsync($"ÇINAR MİMARLIK {token.ToUpperInvariant()}")).ShouldBe([cinar.Id()]);
        (await SearchAsync($"ilgaz yapi {token}")).ShouldBe([ilgaz.Id()]);
        (await SearchAsync($"ILGAZ YAPI {token.ToUpperInvariant()}")).ShouldBe([ilgaz.Id()]);
        (await SearchAsync($"Ilgaz Yapı {token}")).ShouldBe([ilgaz.Id()]);
        (await SearchAsync($"gulsen isikoglu {token}")).ShouldBe([byContact.Id()]);
        (await SearchAsync($"oncelikli-{token}")).ShouldBe([byTag.Id()]);
        (await SearchAsync($"  ÖNCELİKLİ-{token.ToUpperInvariant()}  ")).ShouldBe([byTag.Id()]);
        (await SearchAsync(token)).Length.ShouldBe(5);

        // LIKE joker karakterleri metin olarak aranır.
        (await SearchAsync($"100% {token}")).ShouldBe([percent.Id()]);
        (await SearchAsync($"1_0 {token}")).ShouldBeEmpty();
        // Kaçışsız `_` "100%" içindeki % karakterine eşleşir ve kartı bulurdu.
        (await SearchAsync($"100_ {token}")).ShouldBeEmpty();
        (await SearchAsync($"%{token}")).ShouldBeEmpty();
        (await SearchAsync($"yok-{token}")).ShouldBeEmpty();
    }
}
