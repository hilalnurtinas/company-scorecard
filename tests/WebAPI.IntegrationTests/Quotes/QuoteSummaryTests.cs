using System.Net;
using System.Text.Json;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0007 — AC-8 (özet kartlar: bilinen veriyle toplam, sayı, ortalama yaş; müşteri süzgeci; açık yok)
/// ve AC-9 (durum süzgeci, yaş sütunu). Her test kendi kurumunda çalışır (bilinen veri).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuoteSummaryTests(ApiFactory factory)
{
    [Fact]
    public async Task QuoteSummary_KnownData_Totals()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Özet Kurumu {token}", UserRole.Owner);
        var owner = await client.TokenForAsync(factory, tenant);
        var today = factory.Today();
        var quoteDate = today.AddDays(-30);
        var c1 = await client.CreateCustomerIdAsync(owner, "Birinci Müşteri");
        var c2 = await client.CreateCustomerIdAsync(owner, "İkinci Müşteri");
        var c3 = await client.CreateCustomerIdAsync(owner, "Üçüncü Müşteri");
        var c4 = await client.CreateCustomerIdAsync(owner, "Dördüncü Müşteri");

        async Task SendAsync(Guid customer, string amount, int age) =>
            _ = await client.SentAsync(
                owner,
                customer,
                $"Açık {amount} {age}",
                quoteDate,
                today.AddDays(-age),
                amount
            );

        await SendAsync(c1, "1.250.000,50", 3);
        await SendAsync(c1, "395.000", 4);
        await SendAsync(c2, "10", 3);
        await SendAsync(c2, "20", 4);
        await SendAsync(c2, "30,25", 10);
        await SendAsync(c3, "1", 2);
        await SendAsync(c3, "1", 3);
        await SendAsync(c4, "5", 0);

        // Sayılmayanlar: TASLAK, KAYBEDİLDİ, VAZGEÇİLDİ (taslaktan ve gönderilmişten).
        _ = await client.DraftAsync(owner, c4, "Taslak", quoteDate, "999.999");
        _ = await client.TransitionOkAsync(
            owner,
            await client.SentAsync(owner, c4, "Kayıp", quoteDate, today.AddDays(-5), "777"),
            "lost",
            today,
            "price"
        );
        _ = await client.TransitionOkAsync(
            owner,
            await client.DraftAsync(owner, c4, "Vazgeç T", quoteDate, "888"),
            "abandoned",
            today
        );
        _ = await client.TransitionOkAsync(
            owner,
            await client.SentAsync(owner, c1, "Vazgeç G", quoteDate, quoteDate, "666"),
            "abandoned",
            today
        );

        // AC-8 örneği: 1.250.000,50 + 395.000 → ₺1.645.001; yaşlar 3 ve 4 → 3,5 → 4.
        Summary(await client.SummaryOkAsync(owner, c1)).ShouldBe(("1645000.50", "1645001", 2, 4));

        // Yaşlar 3, 4, 10 → 5,67 → 6.
        Summary(await client.SummaryOkAsync(owner, c2)).ShouldBe(("60.25", "60", 3, 6));

        // Yaşlar 2, 3 → 2,5 → 3 (yarım yukarı).
        Summary(await client.SummaryOkAsync(owner, c3)).ShouldBe(("2.00", "2", 2, 3));

        // Bugün gönderilen teklifin yaşı 0; kapalı ve taslak teklifler sayılmaz.
        Summary(await client.SummaryOkAsync(owner, c4)).ShouldBe(("5.00", "5", 1, 0));

        // Kurumun tamamı: yaşlar 3,4,3,4,10,2,3,0 → 29/8 = 3,625 → 4.
        Summary(await client.SummaryOkAsync(owner)).ShouldBe(("1645067.75", "1645068", 8, 4));

        // Dört rol de okur.
        foreach (var role in new[] { UserRole.Sales, UserRole.Finance, UserRole.Viewer })
        {
            var user = await factory.AddUserAsync(tenant, $"Özet {role} {token}", role);
            var session = await client.TokenForAsync(factory, user);
            Summary(await client.SummaryOkAsync(session)).ShouldBe(("1645067.75", "1645068", 8, 4));
        }
    }

    [Fact]
    public async Task QuoteSummary_CustomerFilter_IgnoresSearchAndStatus()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Süzgeç Özet {token}", UserRole.Sales);
        var session = await client.TokenForAsync(factory, tenant);
        var today = factory.Today();
        var alpha = await client.CreateCustomerIdAsync(session, "Alfa Ltd.");
        var beta = await client.CreateCustomerIdAsync(session, "Beta Ltd.");
        _ = await client.SentAsync(
            session,
            alpha,
            "Alfa iş",
            today.AddDays(-9),
            today.AddDays(-8),
            "100"
        );
        _ = await client.SentAsync(
            session,
            alpha,
            "Alfa ek",
            today.AddDays(-9),
            today.AddDays(-2),
            "50,50"
        );
        _ = await client.SentAsync(
            session,
            beta,
            "Beta iş",
            today.AddDays(-9),
            today.AddDays(-1),
            "1.000"
        );
        _ = await client.DraftAsync(session, alpha, "Alfa taslak", today);

        var alphaSummary = Summary(await client.SummaryOkAsync(session, alpha));
        alphaSummary.ShouldBe(("150.50", "151", 2, 5));
        Summary(await client.SummaryOkAsync(session, beta)).ShouldBe(("1000.00", "1000", 1, 1));
        var all = Summary(await client.SummaryOkAsync(session));
        all.ShouldBe(("1150.50", "1151", 3, 4));

        // Arama ve durum süzgeci özeti etkilemez.
        foreach (
            var extra in new[]
            {
                "search=beta",
                "status=draft",
                "status=lost",
                "search=yok-boyle-bir-sey&status=abandoned",
            }
        )
        {
            Summary(await client.SummaryOkAsync(session, alpha, extra)).ShouldBe(alphaSummary);
            Summary(await client.SummaryOkAsync(session, null, extra)).ShouldBe(all);
        }

        // Listenin süzgeci başka bir sonuç verir; özet aynı kalır.
        (await client.ListByStatusOkAsync(session, "draft", customerId: alpha))
            .Total()
            .ShouldBe(1);

        // Bilinmeyen müşteri: açık teklif yok.
        var none = await client.SummaryOkAsync(session, Guid.CreateVersion7());
        Summary(none).ShouldBe(("0.00", "0", 0, null));
    }

    [Fact]
    public async Task QuoteSummary_NoOpen_ZeroAndDash()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Boş Özet {token}", UserRole.Owner);
        var owner = await client.TokenForAsync(factory, tenant);
        var today = factory.Today();

        // Hiç teklif yok.
        var empty = await client.SummaryOkAsync(owner);
        Summary(empty).ShouldBe(("0.00", "0", 0, null));
        empty.Has("averageAgeDays").ShouldBeFalse();

        // Yalnız taslak ve kapalı teklifler.
        var customerId = await client.CreateCustomerIdAsync(owner, "Kapalı Müşteri");
        _ = await client.DraftAsync(owner, customerId, "Taslak", today, "10");
        _ = await client.TransitionOkAsync(
            owner,
            await client.SentAsync(owner, customerId, "Kayıp", today, today, "20"),
            "lost",
            today,
            "timing"
        );
        _ = await client.TransitionOkAsync(
            owner,
            await client.SentAsync(owner, customerId, "Vazgeç", today, today, "30"),
            "abandoned",
            today
        );
        var closed = await client.SummaryOkAsync(owner);
        Summary(closed).ShouldBe(("0.00", "0", 0, null));
        closed.Has("averageAgeDays").ShouldBeFalse();
        Summary(await client.SummaryOkAsync(owner, customerId)).ShouldBe(("0.00", "0", 0, null));
    }

    [Fact]
    public async Task ListQuotes_StatusFilter_EachOption()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Durum Süzgeci {token}", UserRole.Owner);
        var owner = await client.TokenForAsync(factory, tenant);
        var today = factory.Today();
        var quoteDate = today.AddDays(-3);
        var mavi = await client.CreateCustomerIdAsync(owner, "Mavi Ltd.");
        var yesil = await client.CreateCustomerIdAsync(owner, "Yeşil Ltd.");

        var draft = await client.DraftAsync(owner, mavi, "Çatı taslak", quoteDate);
        var sent = await client.SentAsync(owner, mavi, "Çatı gönderilen", quoteDate, today);
        var sentOther = await client.SentAsync(owner, yesil, "Cephe gönderilen", quoteDate, today);
        var lost = await client.TransitionOkAsync(
            owner,
            await client.SentAsync(owner, mavi, "Çatı kayıp", quoteDate, quoteDate),
            "lost",
            today,
            "price"
        );
        var abandoned = await client.TransitionOkAsync(
            owner,
            await client.DraftAsync(owner, yesil, "Cephe vazgeç", quoteDate),
            "abandoned",
            today
        );
        Guid[] everything = [draft.Id(), sent.Id(), sentOther.Id(), lost.Id(), abandoned.Id()];

        var expected = new Dictionary<string, Guid[]>(StringComparer.Ordinal)
        {
            ["all"] = everything,
            ["open"] = [sent.Id(), sentOther.Id()],
            ["draft"] = [draft.Id()],
            ["sent"] = [sent.Id(), sentOther.Id()],
            ["lost"] = [lost.Id()],
            ["abandoned"] = [abandoned.Id()],
        };
        foreach (var (status, ids) in expected)
        {
            var page = await client.ListByStatusOkAsync(owner, status);
            page.Ids().ShouldBe(ids, ignoreOrder: true, customMessage: status);
            page.Total().ShouldBe(ids.Length, status);
            page.Items()
                .Select(q => q.Text("status"))
                .ShouldAllBe(s =>
                    status == "all" || (status == "open" ? s == "sent" : s == status)
                );
        }

        // Varsayılan Tümü; boş değer de Tümü.
        (await client.ListByStatusOkAsync(owner, null))
            .Ids()
            .ShouldBe(everything, ignoreOrder: true);
        (await client.ListByStatusOkAsync(owner, "")).Ids().ShouldBe(everything, ignoreOrder: true);

        // Arama ve müşteri süzgeciyle birleşir.
        (await client.ListByStatusOkAsync(owner, "open", search: "catı"))
            .Ids()
            .ShouldBe([sent.Id()]);
        (await client.ListByStatusOkAsync(owner, "open", customerId: yesil))
            .Ids()
            .ShouldBe([sentOther.Id()]);
        (await client.ListByStatusOkAsync(owner, "abandoned", search: "çatı")).Total().ShouldBe(0);
        (await client.ListByStatusOkAsync(owner, "lost", search: "çatı", customerId: mavi))
            .Ids()
            .ShouldBe([lost.Id()]);

        // Tanımsız süzgeç değeri alan hatasıdır. "won" spec 0011 Req 14 ile geçerli (plan 0011 A-5);
        // kodlar büyük-küçük harfe duyarlıdır.
        foreach (var invalid in new[] { "Won", "revised", "Sent", "OPEN", "closed" })
        {
            using var response = await client.ListByStatusAsync(owner, invalid);
            var problem = await response.ShouldBeProblemAsync(
                HttpStatusCode.BadRequest,
                "request.validation_failed"
            );
            problem.FieldErrors().ShouldBe(new[] { ("status", "Geçerli bir durum seçin.") });
        }
    }

    [Fact]
    public async Task ListQuotes_AgeDays_OpenOnly()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Yaş Kurumu {token}", UserRole.Sales);
        var session = await client.TokenForAsync(factory, tenant);
        var today = factory.Today();
        var quoteDate = today.AddDays(-20);
        var customerId = await client.CreateCustomerIdAsync(session, "Yaş Müşteri");

        var week = await client.SentAsync(
            session,
            customerId,
            "Bir hafta",
            quoteDate,
            today.AddDays(-7)
        );
        var fresh = await client.SentAsync(session, customerId, "Bugün", quoteDate, today);
        var draft = await client.DraftAsync(session, customerId, "Taslak", quoteDate);
        var lost = await client.TransitionOkAsync(
            session,
            await client.SentAsync(session, customerId, "Kayıp", quoteDate, today.AddDays(-12)),
            "lost",
            today,
            "competitor"
        );
        var abandoned = await client.TransitionOkAsync(
            session,
            await client.SentAsync(session, customerId, "Vazgeç", quoteDate, today.AddDays(-9)),
            "abandoned",
            today
        );

        var items = (await client.ListByStatusOkAsync(session, "all"))
            .Items()
            .ToDictionary(q => q.Id());
        items[week.Id()].GetProperty("ageDays").GetInt32().ShouldBe(7);
        items[fresh.Id()].GetProperty("ageDays").GetInt32().ShouldBe(0);
        foreach (var closed in new[] { draft, lost, abandoned })
        {
            items[closed.Id()].Has("ageDays").ShouldBeFalse();
            (await client.GetQuoteOkAsync(session, closed.Id())).Has("ageDays").ShouldBeFalse();
        }

        (await client.GetQuoteOkAsync(session, week.Id()))
            .GetProperty("ageDays")
            .GetInt32()
            .ShouldBe(7);
    }

    private static (string, string, int, int?) Summary(JsonElement summary) =>
        (
            summary.Text("openTotal"),
            summary.Text("openTotalWhole"),
            summary.GetProperty("openCount").GetInt32(),
            summary.Has("averageAgeDays") ? summary.GetProperty("averageAgeDays").GetInt32() : null
        );
}
