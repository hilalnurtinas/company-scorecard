using System.Text.Json;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using CompanyScorecard.WebAPI.IntegrationTests.Targets;

namespace CompanyScorecard.WebAPI.IntegrationTests.Scorecard;

/// <summary>
/// Spec 0016 — kahraman kartlar: AC-1 (hedef → gerçekleşme, nakit esası, oran aşağı, kalan, aşılan), AC-2 (bu
/// ay hedef yok; elle çeyrek hedefi kartı etkilemez), AC-3 (açık hat ve geciken tahsilat ilgili ekranların
/// özetleriyle aynı; bu ayın BEKLİYOR satırı gecikmiş değil; sıfır durumları), AC-4 (gelir − gider: gider alanı
/// yok, gelir bu ayın gerçekleşmesi). Uygulamanın saati 2026-12-06 (İstanbul); her test kendi kurumunda.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ScorecardCardTests(ApiFactory factory)
{
    private static readonly Period November = new(2026, 11);

    [Fact]
    public async Task GetScorecard_TargetCard_CashBasis()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.ScorecardTenantAsync(
            factory,
            "Hedef Kartı"
        );
        _ = await client.SetTargetOkAsync(owner, 2026, TargetScope.Month, 12, "450.000");
        var (_, job) = await client.WonJobAsync(
            owner,
            customer,
            "Hedef kartı",
            new DateOnly(2026, 11, 5),
            "1.800.000",
            3
        );
        var lines = job.JobLines();

        // Geri alınmış tahsilat hiçbir aya sayılmaz (Kasım'da tahsil edilip geri alındı).
        await client.CollectOkAsync(
            finance,
            lines[1].Id(),
            "20.000,00",
            new DateOnly(2026, 11, 20)
        );
        await client.ReverseOkAsync(finance, lines[1].Id(), "Yanlış tahsilat");

        // Kasım dönemli satırın Aralık'ta tahsili Aralık'a sayılır (BR-9, nakit esası).
        await client.CollectOkAsync(
            finance,
            lines[0].Id(),
            "135.000,00",
            new DateOnly(2026, 12, 3)
        );
        var scorecard = await client.ScorecardOkAsync(owner);
        scorecard.Text("month").ShouldBe("2026-12");
        var card = scorecard.TargetCard();
        card.PropertyNames().ShouldBe(["actualWhole", "percent", "remainingWhole", "targetWhole"]);
        card.Text("actualWhole").ShouldBe("135000");
        card.Text("targetWhole").ShouldBe("450000");
        card.GetProperty("percent").GetInt32().ShouldBe(30);
        card.Text("remainingWhole").ShouldBe("315000");
        scorecard.IncomeCard().Text("incomeWhole").ShouldBe("135000");
        scorecard.ChartMonth("2026-11").Text("actualWhole").ShouldBe("0");
        scorecard.ChartMonth("2026-12").Text("actualWhole").ShouldBe("135000");
        scorecard.ChartMonth("2026-12").Text("targetWhole").ShouldBe("450000");

        // ₺448.200 → %99,6 → %99 (aşağı).
        await CollectRemainderAsync("313.200,00");
        card = (await client.ScorecardOkAsync(owner)).TargetCard();
        card.Text("actualWhole").ShouldBe("448200");
        card.GetProperty("percent").GetInt32().ShouldBe(99);
        card.Text("remainingWhole").ShouldBe("1800");
        card.Has("exceededWhole").ShouldBeFalse();

        // ₺450.000 → %100, kalan ₺0; aşılan yok.
        await CollectRemainderAsync("1.800,00");
        card = (await client.ScorecardOkAsync(finance)).TargetCard();
        card.Text("actualWhole").ShouldBe("450000");
        card.GetProperty("percent").GetInt32().ShouldBe(100);
        card.Text("remainingWhole").ShouldBe("0");
        card.Has("exceededWhole").ShouldBeFalse();

        // ₺504.000 → %112 · hedef ₺54.000 aşıldı; kalan yok.
        await CollectRemainderAsync("54.000,00");
        scorecard = await client.ScorecardOkAsync(owner);
        card = scorecard.TargetCard();
        card.PropertyNames().ShouldBe(["actualWhole", "exceededWhole", "percent", "targetWhole"]);
        card.Text("actualWhole").ShouldBe("504000");
        card.GetProperty("percent").GetInt32().ShouldBe(112);
        card.Text("exceededWhole").ShouldBe("54000");
        scorecard.IncomeCard().Text("incomeWhole").ShouldBe("504000");
        scorecard.ChartMonth("2026-11").Text("actualWhole").ShouldBe("0");

        async Task CollectRemainderAsync(string amount) =>
            _ = await client.CollectOkAsync(
                finance,
                await factory.PendingLineIdAsync(tenant, job.JobId(), November),
                amount,
                new DateOnly(2026, 12, 4)
            );
    }

    [Fact]
    public async Task GetScorecard_NoMonthTarget_ManualQuarterIgnored()
    {
        using var client = factory.CreateClient();
        var (_, owner, finance, customer) = await client.ScorecardTenantAsync(factory, "Hedef Yok");
        var (_, job) = await client.WonJobAsync(
            owner,
            customer,
            "Hedefsiz",
            new DateOnly(2026, 11, 5),
            "300.000",
            1
        );
        await client.CollectOkAsync(
            finance,
            job.JobLines()[0].Id(),
            "120.000,50",
            new DateOnly(2026, 12, 2)
        );

        // Elle 4. çeyrek hedefi ve Kasım ay hedefi var; Aralık ay hedefi yok.
        _ = await client.SetTargetOkAsync(owner, 2026, TargetScope.Quarter, 4, "1.200.000");
        _ = await client.SetTargetOkAsync(owner, 2026, TargetScope.Month, 11, "100.000");

        var scorecard = await client.ScorecardOkAsync(owner);
        var card = scorecard.TargetCard();
        card.PropertyNames().ShouldBe(["actualWhole"]);
        card.Text("actualWhole").ShouldBe("120001");
        scorecard.ChartMonth("2026-12").Has("targetWhole").ShouldBeFalse();
        scorecard.ChartMonth("2026-11").Text("targetWhole").ShouldBe("100000");
        scorecard.ChartMonth("2026-10").Has("targetWhole").ShouldBeFalse();
        scorecard.GetProperty("isEmpty").GetBoolean().ShouldBeFalse();

        // Aralık ay hedefi konulunca kart hedefi gösterir; kaldırılınca yine "hedef yok".
        _ = await client.SetTargetOkAsync(owner, 2026, TargetScope.Month, 12, "240.000");
        card = (await client.ScorecardOkAsync(owner)).TargetCard();
        card.Text("targetWhole").ShouldBe("240000");
        card.GetProperty("percent").GetInt32().ShouldBe(50);
        card.Text("remainingWhole").ShouldBe("120000");

        _ = await client.RemoveTargetOkAsync(owner, 2026, TargetScope.Month, 12);
        (await client.ScorecardOkAsync(owner))
            .TargetCard()
            .PropertyNames()
            .ShouldBe(["actualWhole"]);
    }

    /// <summary>
    /// Plan R1 (tanım birliği): açık hat kartı Teklif Hattı özetiyle (spec 0007 Req 9), geciken tahsilat ve bu
    /// ayın gerçekleşmesi İş ve Gelir Planı özetiyle (spec 0012 Req 4) aynı sayıları taşır. TASLAK, KAZANILDI,
    /// KAYBEDİLDİ, VAZGEÇİLDİ hatta girmez; REVİZYONDA girer.
    /// </summary>
    [Fact]
    public async Task Scorecard_MatchesQuoteAndCollectionSummaries()
    {
        using var client = factory.CreateClient();
        var (_, owner, finance, customer) = await client.ScorecardTenantAsync(
            factory,
            "Tanım Birliği"
        );
        var today = factory.Today();
        var quoteDate = today.AddDays(-30);

        // Hatta girmeyenler önce: sıfır durumu "Açık teklif yok".
        var empty = await client.ScorecardOkAsync(owner);
        empty.PipelineCard().PropertyNames().ShouldBe(["openCount", "openTotalWhole"]);
        empty.PipelineCard().Text("openTotalWhole").ShouldBe("0");
        empty.PipelineCard().GetProperty("openCount").GetInt32().ShouldBe(0);
        empty.OverdueCard().Text("overdueWhole").ShouldBe("0");
        empty.OverdueCard().GetProperty("overdueCount").GetInt32().ShouldBe(0);

        _ = await client.SentAsync(
            owner,
            customer,
            "Açık 1",
            quoteDate,
            today.AddDays(-4),
            "100.000,50"
        );
        _ = await client.SentAsync(
            owner,
            customer,
            "Açık 2",
            quoteDate,
            today.AddDays(-2),
            "50.000"
        );
        var revised = await client.SentAsync(
            owner,
            customer,
            "Revizyonda",
            quoteDate,
            today.AddDays(-10),
            "30.000"
        );
        _ = await client.OpenRevisionOkAsync(owner, revised, today);
        _ = await client.DraftAsync(owner, customer, "Taslak", quoteDate, "999.999");
        _ = await client.TransitionOkAsync(
            owner,
            await client.SentAsync(owner, customer, "Kayıp", quoteDate, today.AddDays(-5), "777"),
            "lost",
            today,
            "price"
        );
        _ = await client.TransitionOkAsync(
            owner,
            await client.DraftAsync(owner, customer, "Vazgeç", quoteDate, "888"),
            "abandoned",
            today
        );

        // Kazanılmış iş: Ekim, Kasım, Aralık dönemli satırlar; Ekim ve Kasım GECİKTİ, Aralık değil.
        var (_, job) = await client.WonJobAsync(
            owner,
            customer,
            "Kazanıldı",
            new DateOnly(2026, 10, 5),
            "3.000,75",
            3,
            "2026-10"
        );
        var lines = job.JobLines();
        await client.CollectOkAsync(finance, lines[2].Id(), "400,25", today);

        var scorecard = await client.ScorecardOkAsync(finance);
        var quoteSummary = await client.SummaryOkAsync(finance);
        var collectionSummary = await client.CollectionSummaryOkAsync(finance);

        // Açık hat: 100.000,50 + 50.000 + 30.000 → ₺180.001; yaşlar 4, 2, 10 → 5,33 → 5.
        var pipeline = scorecard.PipelineCard();
        pipeline.Text("openTotalWhole").ShouldBe("180001");
        pipeline.GetProperty("openCount").GetInt32().ShouldBe(3);
        pipeline.GetProperty("averageAgeDays").GetInt32().ShouldBe(5);
        pipeline.Text("openTotalWhole").ShouldBe(quoteSummary.Text("openTotalWhole"));
        pipeline
            .GetProperty("openCount")
            .GetInt32()
            .ShouldBe(quoteSummary.GetProperty("openCount").GetInt32());
        pipeline
            .GetProperty("averageAgeDays")
            .GetInt32()
            .ShouldBe(quoteSummary.GetProperty("averageAgeDays").GetInt32());

        // Geciken tahsilat ve bu ayın gerçekleşmesi İş ve Gelir Planı özetiyle aynı.
        var overdue = scorecard.OverdueCard();
        overdue.Text("overdueWhole").ShouldBe(collectionSummary.Text("overdueWhole"));
        overdue
            .GetProperty("overdueCount")
            .GetInt32()
            .ShouldBe(collectionSummary.GetProperty("overdueCount").GetInt32());
        overdue.GetProperty("overdueCount").GetInt32().ShouldBe(2);
        overdue.Text("overdueWhole").ShouldBe("2001");
        scorecard
            .TargetCard()
            .Text("actualWhole")
            .ShouldBe(collectionSummary.Text("collectedWhole"));
        scorecard.TargetCard().Text("actualWhole").ShouldBe("400");
    }

    [Fact]
    public async Task GetScorecard_OverdueExcludesThisMonth()
    {
        using var client = factory.CreateClient();
        var (_, owner, finance, customer) = await client.ScorecardTenantAsync(factory, "Gecikme");

        // Ekim, Kasım, Aralık, Ocak dönemli dört satır, her biri ₺1.000,25.
        var (_, job) = await client.WonJobAsync(
            owner,
            customer,
            "Gecikme",
            new DateOnly(2026, 10, 5),
            "4.001",
            4,
            "2026-10"
        );
        var lines = job.JobLines();

        var scorecard = await client.ScorecardOkAsync(owner);
        Overdue(scorecard).ShouldBe(("2001", 2));
        Overdue(scorecard).ShouldBe(Overdue(await client.CollectionSummaryOkAsync(owner)));

        // Kasım satırı tahsil edilince yalnız Ekim gecikmiş kalır; Aralık (bu ay) hiç gecikmiş sayılmaz.
        await client.CollectOkAsync(finance, lines[1].Id(), "1.000,25", factory.Today());
        Overdue(await client.ScorecardOkAsync(owner)).ShouldBe(("1000", 1));

        await client.CollectOkAsync(finance, lines[0].Id(), "1.000,25", factory.Today());
        var none = await client.ScorecardOkAsync(owner);
        Overdue(none).ShouldBe(("0", 0));
        Overdue(none).ShouldBe(Overdue(await client.CollectionSummaryOkAsync(owner)));
    }

    [Fact]
    public async Task GetScorecard_IncomeHasNoExpense()
    {
        using var client = factory.CreateClient();
        var (_, owner, finance, customer) = await client.ScorecardTenantAsync(factory, "Gelir");

        // Tahsilat yokken gelir ₺0; gider alanı ya da hesaplanmış bir sonuç (gelir − 0) yok.
        var zero = await client.ScorecardOkAsync(owner);
        zero.IncomeCard().PropertyNames().ShouldBe(["incomeWhole"]);
        zero.IncomeCard().Text("incomeWhole").ShouldBe("0");

        var (_, job) = await client.WonJobAsync(
            owner,
            customer,
            "Gelir",
            new DateOnly(2026, 11, 5),
            "10.000",
            1
        );
        await client.CollectOkAsync(
            finance,
            job.JobLines()[0].Id(),
            "2.500,50",
            new DateOnly(2026, 12, 1)
        );

        var scorecard = await client.ScorecardOkAsync(owner);
        scorecard.IncomeCard().PropertyNames().ShouldBe(["incomeWhole"]);
        scorecard.IncomeCard().Text("incomeWhole").ShouldBe("2501");
        scorecard
            .IncomeCard()
            .Text("incomeWhole")
            .ShouldBe(scorecard.TargetCard().Text("actualWhole"));
        AllNames(scorecard)
            .ShouldNotContain(n =>
                n.Contains("expense", StringComparison.OrdinalIgnoreCase)
                || n.Contains("profit", StringComparison.OrdinalIgnoreCase)
                || n.Contains("net", StringComparison.OrdinalIgnoreCase)
            );
    }

    private static (string Whole, int Count) Overdue(JsonElement element)
    {
        var card = element.TryGetProperty("overdue", out var nested) ? nested : element;
        return (card.Text("overdueWhole"), card.GetProperty("overdueCount").GetInt32());
    }

    private static IEnumerable<string> AllNames(JsonElement element) =>
        element.ValueKind switch
        {
            JsonValueKind.Object => element
                .EnumerateObject()
                .SelectMany(p => AllNames(p.Value).Prepend(p.Name)),
            JsonValueKind.Array => element.EnumerateArray().SelectMany(AllNames),
            _ => [],
        };
}
