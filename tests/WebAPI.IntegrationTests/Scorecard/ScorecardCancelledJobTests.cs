using System.Text.Json;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Jobs;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using CompanyScorecard.WebAPI.IntegrationTests.Targets;

namespace CompanyScorecard.WebAPI.IntegrationTests.Scorecard;

/// <summary>
/// Spec 0031 — AC-4 (Req 7, BR-17; plan R5): iptal edilmiş işin tahsil edilmemiş satırları (gecikmiş dahil) karnenin
/// geciken tahsilat kartına ve ileri 3 ay projeksiyonundaki planlı gelire girmez; gerçekleşme (hedef kartı, grafik)
/// değişmez ve iptal "geçmiş ay değişti" işareti üretmez. Bugün 2026-12-06 (İstanbul).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ScorecardCancelledJobTests(ApiFactory factory)
{
    [Fact]
    public async Task Scorecard_CancelledJob_OverdueAndProjectionExclude()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.ScorecardTenantAsync(
            factory,
            "İptal Karne"
        );
        var wonDate = new DateOnly(2026, 10, 5);
        _ = await client.SetTargetOkAsync(owner, 2026, TargetScope.Month, 12, "10.000");
        _ = await client.SetTargetOkAsync(owner, 2027, TargetScope.Month, 1, "2.000");

        // İptal edilecek iş: Ekim–Mart, 6 × ₺1.000; kalan iş: Ekim–Mart, 6 × ₺500.
        var (cancelQuote, toCancel) = await client.WonJobAsync(
            owner,
            customer,
            "İptal edilecek",
            wonDate,
            "6.000",
            6,
            "2026-10"
        );
        var (_, kept) = await client.WonJobAsync(
            owner,
            customer,
            "Kalan",
            wonDate,
            "3.000",
            6,
            "2026-10"
        );

        // İptal edilecek işin Kasım satırı Aralık'ta tahsil edilir (Ekim satırı GECİKTİ kalır); kalan işin Aralık
        // satırı Kasım'da tahsil edilir (geçmiş ay düzeltmesi: Kasım işaretli).
        await client.CollectOkAsync(
            finance,
            toCancel.JobLines()[1].Id(),
            "1.000,00",
            factory.Today()
        );
        await client.CollectOkAsync(
            finance,
            kept.JobLines()[2].Id(),
            "500,00",
            new DateOnly(2026, 11, 20)
        );

        var before = await client.ScorecardOkAsync(owner);
        Overdue(before).ShouldBe(("2000", 3));
        before.TargetCard().Text("actualWhole").ShouldBe("1000");
        Planned(before).ShouldBe(["1500", "1500", "1500"]);
        var flaggedBefore = before.FlaggedPeriods();
        flaggedBefore.ShouldBe(["2026-11"]);

        await client.CancelJobOkAsync(
            owner,
            await client.JobOkAsync(owner, cancelQuote.Id()),
            "Fesih"
        );

        var after = await client.ScorecardOkAsync(owner);

        // Geciken kart: yalnız kalan işin Ekim ve Kasım satırları; gelir planı özetiyle aynı.
        Overdue(after).ShouldBe(("1000", 2));
        Overdue(after).ShouldBe(Overdue(await client.CollectionSummaryOkAsync(owner)));

        // Projeksiyon: iptal işin Ocak–Mart satırları planlı gelirden düşer.
        Planned(after).ShouldBe(["500", "500", "500"]);
        after.ProjectionMonth("2027-01").Text("differenceWhole").ShouldBe("1500");

        // Gerçekleşme ve geçmiş ay işareti değişmez.
        after.TargetCard().GetRawText().ShouldBe(before.TargetCard().GetRawText());
        after
            .ChartMonths()
            .Select(m => m.GetRawText())
            .ShouldBe(before.ChartMonths().Select(m => m.GetRawText()));
        after.FlaggedPeriods().ShouldBe(flaggedBefore);
        after.IncomeCard().GetRawText().ShouldBe(before.IncomeCard().GetRawText());
        await factory.ShouldKeepContractSumAsync(tenant, toCancel.JobId());
    }

    /// <summary>
    /// Gecikmiş satırı olan işin iptali: geciken kart iptal işin gecikmiş satırını saymaz (yalnız o iş varken sıfır).
    /// </summary>
    [Fact]
    public async Task Scorecard_CancelledJob_OverdueCardDrops()
    {
        using var client = factory.CreateClient();
        var (_, owner, _, customer) = await client.ScorecardTenantAsync(factory, "İptal Gecikme");
        var (quote, _) = await client.WonJobAsync(
            owner,
            customer,
            "Gecikmiş",
            new DateOnly(2026, 10, 5),
            "4.001",
            4,
            "2026-10"
        );
        Overdue(await client.ScorecardOkAsync(owner)).ShouldBe(("2001", 2));

        await client.CancelJobOkAsync(owner, await client.JobOkAsync(owner, quote.Id()), "Fesih");

        var scorecard = await client.ScorecardOkAsync(owner);
        Overdue(scorecard).ShouldBe(("0", 0));
        Planned(scorecard).ShouldBe(["0", "0", "0"]);
    }

    private static (string Whole, int Count) Overdue(JsonElement element)
    {
        var card = element.TryGetProperty("overdue", out var nested) ? nested : element;
        return (card.Text("overdueWhole"), card.GetProperty("overdueCount").GetInt32());
    }

    private static string[] Planned(JsonElement scorecard) =>
        [.. scorecard.Projection().Select(m => m.Text("plannedWhole"))];
}
