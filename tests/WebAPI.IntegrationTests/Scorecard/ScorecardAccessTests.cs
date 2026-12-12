using System.Net;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using CompanyScorecard.WebAPI.IntegrationTests.Targets;

namespace CompanyScorecard.WebAPI.IntegrationTests.Scorecard;

/// <summary>
/// Spec 0016 — AC-8 (boş karne: kartlar sıfır, grafik ve projeksiyon boş değerlerle), AC-11 (dört rol aynı
/// değerleri görür; başka kurumun teklif, satır, tahsilat, hedef ve olayları girmez; oturumsuz istek reddedilir;
/// karne hiçbir şey yazmaz). Uygulamanın saati 2026-12-06 (İstanbul); her test kendi kurumunda.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ScorecardAccessTests(ApiFactory factory)
{
    [Fact]
    public async Task GetScorecard_EmptyOrganization()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.TargetTenantAsync(factory, "Karne Boş");

        var scorecard = await client.ScorecardOkAsync(owner);
        ShouldBeEmpty(scorecard);

        // Müşteri karneyi doldurmaz (teklif, iş ve hedef sayılır).
        _ = await client.CreateCustomerIdAsync(owner, $"Boş Müşteri {CustomerRequests.NewToken()}");
        ShouldBeEmpty(await client.ScorecardOkAsync(owner));

        // Konmuş hedef karneyi doldurur; kaldırılmış hedef doldurmaz (plan R7).
        _ = await client.SetTargetOkAsync(owner, 2027, TargetScope.Month, 3, "10.000");
        (await client.ScorecardOkAsync(owner)).GetProperty("isEmpty").GetBoolean().ShouldBeFalse();
        _ = await client.RemoveTargetOkAsync(owner, 2027, TargetScope.Month, 3);
        ShouldBeEmpty(await client.ScorecardOkAsync(owner));

        // Taslak teklif de doldurur.
        var customer = await client.CreateCustomerIdAsync(
            owner,
            $"Boş Müşteri {CustomerRequests.NewToken()}"
        );
        _ = await client.DraftAsync(owner, customer, "İlk teklif", factory.Today());
        (await client.ScorecardOkAsync(owner)).GetProperty("isEmpty").GetBoolean().ShouldBeFalse();
        (await factory.TargetsAsync(tenant)).ShouldHaveSingleItem().Amount.ShouldBeNull();
    }

    [Fact]
    public async Task GetScorecard_AllRolesSameValues()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.ScorecardTenantAsync(
            factory,
            "Roller"
        );
        await SeedChainAsync(client, owner, finance, customer);
        var token = CustomerRequests.NewToken();
        var sales = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, $"Satış {token}", UserRole.Sales)
        );
        var viewer = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, $"Görüntüleyici {token}", UserRole.Viewer)
        );

        var expected = await client.ScorecardTextAsync(owner);
        expected.ShouldContain("\"isEmpty\":false");
        foreach (var session in new[] { sales, finance, viewer })
        {
            (await client.ScorecardTextAsync(session)).ShouldBe(expected);
        }
    }

    [Fact]
    public async Task GetScorecard_OtherTenantExcluded()
    {
        using var client = factory.CreateClient();
        var (_, ownerA, financeA, customerA) = await client.ScorecardTenantAsync(
            factory,
            "Kurum A"
        );
        await SeedChainAsync(client, ownerA, financeA, customerA);
        var a = await client.ScorecardOkAsync(ownerA);
        a.FlaggedPeriods().ShouldNotBeEmpty();

        // Boş B kurumu A'nın hiçbir değerini görmez.
        var (_, ownerB, financeB, customerB) = await client.ScorecardTenantAsync(
            factory,
            "Kurum B"
        );
        ShouldBeEmpty(await client.ScorecardOkAsync(ownerB));
        ShouldBeEmpty(await client.ScorecardOkAsync(financeB));

        // B'nin kendi verisi: yalnız onun değerleri.
        _ = await client.SetTargetOkAsync(ownerB, 2026, TargetScope.Month, 12, "1.000");
        _ = await client.WonJobAsync(
            ownerB,
            customerB,
            "B işi",
            new DateOnly(2026, 12, 1),
            "300",
            1,
            "2027-01"
        );
        var b = await client.ScorecardOkAsync(ownerB);
        b.GetProperty("isEmpty").GetBoolean().ShouldBeFalse();
        b.TargetCard().Text("actualWhole").ShouldBe("0");
        b.TargetCard().Text("targetWhole").ShouldBe("1000");
        b.PipelineCard().Text("openTotalWhole").ShouldBe("0");
        b.PipelineCard().GetProperty("openCount").GetInt32().ShouldBe(0);
        b.OverdueCard().Text("overdueWhole").ShouldBe("0");
        b.ChartMonths().ShouldAllBe(m => m.Text("actualWhole") == "0");
        b.FlaggedPeriods().ShouldBeEmpty();
        b.ProjectionMonth("2027-01").Text("plannedWhole").ShouldBe("300");
        b.ProjectionMonth("2027-02").Text("plannedWhole").ShouldBe("0");

        // A'nın karnesi B'nin verisinden etkilenmez.
        (await client.ScorecardOkAsync(ownerA)).GetRawText().ShouldBe(a.GetRawText());
    }

    [Fact]
    public async Task GetScorecard_Anonymous_Unauthorized()
    {
        using var client = factory.CreateClient();
        var (_, owner) = await client.TargetTenantAsync(factory, "Karne Oturumsuz");

        foreach (var session in new[] { null, "bozuk-token" })
        {
            using var response = await client.ScorecardAsync(session);
            await response.ShouldBeProblemAsync(
                HttpStatusCode.Unauthorized,
                "auth.unauthenticated"
            );
        }

        // Süresi dolmuş oturum (erişim token'ı 15 dk).
        factory.Clock.Advance(TimeSpan.FromMinutes(15));
        using var expired = await client.ScorecardAsync(owner);
        await expired.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    /// <summary>
    /// Değişmez 4, yasak 4 (plan R5): karne istekleri öncesi ve sonrası kurumun teklif, satır ve hedef kayıtları
    /// (<c>xmin</c> sürümleriyle) ve tüm tablo sayıları aynıdır.
    /// </summary>
    [Fact]
    public async Task GetScorecard_WritesNothing()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.ScorecardTenantAsync(
            factory,
            "Salt Okuma"
        );
        await SeedChainAsync(client, owner, finance, customer);
        var before = await factory.ChainStateAsync(tenant);
        before.ShouldContain("teklif ");
        before.ShouldContain("satır ");
        before.ShouldContain("hedef ");

        _ = await client.ScorecardOkAsync(owner);
        _ = await client.ScorecardOkAsync(finance);

        (await factory.ChainStateAsync(tenant)).ShouldBe(before);
    }

    /// <summary>
    /// Zincirin her halkası: açık teklif, kazanılmış iş (gecikmiş, bu ay ve gelecek dönemli satırlar), bu ay ve
    /// geçmiş aya tarihli tahsilat, geri alınmış tahsilat, ay ve çeyrek hedefleri.
    /// </summary>
    private async Task SeedChainAsync(
        HttpClient client,
        string owner,
        string finance,
        Guid customer
    )
    {
        var today = factory.Today();
        _ = await client.SentAsync(
            owner,
            customer,
            "Açık",
            today.AddDays(-20),
            today.AddDays(-6),
            "75.000,50"
        );
        var (_, job) = await client.WonJobAsync(
            owner,
            customer,
            "Zincir",
            new DateOnly(2026, 10, 5),
            "40.000",
            4,
            "2026-10"
        );
        var lines = job.JobLines();
        await client.CollectOkAsync(finance, lines[0].Id(), "4.000,00", new DateOnly(2026, 11, 20));
        await client.CollectOkAsync(finance, lines[2].Id(), "10.000,00", today);
        await client.CollectOkAsync(finance, lines[1].Id(), "10.000,00", new DateOnly(2026, 11, 2));
        await client.ReverseOkAsync(finance, lines[1].Id(), "Yanlış tahsilat");
        _ = await client.SetTargetOkAsync(owner, 2026, TargetScope.Month, 11, "30.000");
        _ = await client.SetTargetOkAsync(owner, 2026, TargetScope.Month, 12, "45.000");
        _ = await client.SetTargetOkAsync(owner, 2027, TargetScope.Month, 1, "50.000");
        _ = await client.SetTargetOkAsync(owner, 2026, TargetScope.Quarter, 4, "120.000");
    }

    private static void ShouldBeEmpty(System.Text.Json.JsonElement scorecard)
    {
        scorecard.GetProperty("isEmpty").GetBoolean().ShouldBeTrue();
        scorecard.Text("month").ShouldBe("2026-12");
        scorecard.TargetCard().PropertyNames().ShouldBe(["actualWhole"]);
        scorecard.TargetCard().Text("actualWhole").ShouldBe("0");
        scorecard.PipelineCard().PropertyNames().ShouldBe(["openCount", "openTotalWhole"]);
        scorecard.PipelineCard().Text("openTotalWhole").ShouldBe("0");
        scorecard.PipelineCard().GetProperty("openCount").GetInt32().ShouldBe(0);
        scorecard.IncomeCard().Text("incomeWhole").ShouldBe("0");
        scorecard.OverdueCard().Text("overdueWhole").ShouldBe("0");
        scorecard.OverdueCard().GetProperty("overdueCount").GetInt32().ShouldBe(0);
        var months = scorecard.ChartMonths();
        months
            .Periods()
            .ShouldBe(["2026-07", "2026-08", "2026-09", "2026-10", "2026-11", "2026-12"]);
        foreach (var month in months)
        {
            month.PropertyNames().ShouldBe(["actualWhole", "pastMonthChanged", "period"]);
            month.Text("actualWhole").ShouldBe("0");
            month.PastMonthChanged().ShouldBeFalse();
        }

        var projection = scorecard.Projection();
        projection.Periods().ShouldBe(["2027-01", "2027-02", "2027-03"]);
        foreach (var month in projection)
        {
            month
                .PropertyNames()
                .ShouldBe(["netWhole", "period", "plannedExpenseWhole", "plannedWhole"]);
            month.Text("plannedWhole").ShouldBe("0");
        }
    }
}
