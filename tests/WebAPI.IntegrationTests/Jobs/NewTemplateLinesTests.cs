using System.Text.Json;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using CompanyScorecard.WebAPI.IntegrationTests.Scorecard;

namespace CompanyScorecard.WebAPI.IntegrationTests.Jobs;

/// <summary>
/// Spec 0032 — AC-10 (Req 12): aylık tekrarlı ve elle işin satırları sıradan gelir planı satırlarıdır — kısmi
/// tahsilat satırı böler ve iş toplamı sözleşme tutarına eşit kalır; dönemi geçmiş BEKLİYOR satır GECİKTİ
/// hesaplanır; iş iptalinde tahsil edilmemiş satırlar İPTAL görünür; karne projeksiyonunun planlı geliri bu
/// satırları içerir. Mevcut yardımcılar (tahsilat, iş iptali, karne) kullanılır. Bugün 2026-12-06 (İstanbul).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class NewTemplateLinesTests(ApiFactory factory)
{
    private static readonly DateOnly WonDate = new(2026, 10, 5);

    [Fact]
    public async Task NewTemplateLines_PartialCollect_SplitKeepsTotal()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Yeni Şablon Bölme"
        );
        var (recurringQuote, recurring) = await RecurringJobAsync(client, owner, customer);
        var (manualQuote, manual) = await ManualJobAsync(client, owner, customer);

        foreach (
            var (quote, job, amount) in new[]
            {
                (recurringQuote, recurring, "400,00"),
                (manualQuote, manual, "200,00"),
            }
        )
        {
            var linesBefore = job.JobLines().Length;
            var first = job.JobLines()[0];
            await client.CollectOkAsync(finance, first.Id(), amount, factory.Today());

            var after = await client.JobOkAsync(owner, quote.Id());
            after.JobLines().Length.ShouldBe(linesBefore + 1);
            after
                .JobLines()
                .Where(l => l.Text("period") == first.Text("period"))
                .Select(l => l.Text("status"))
                .Order(StringComparer.Ordinal)
                .ShouldBe(["collected", "overdue"]);
            after.Text("contractAmount").ShouldBe(job.Text("contractAmount"));
            after.GetProperty("installments").GetInt32().ShouldBe(linesBefore);
            await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
        }
    }

    [Fact]
    public async Task NewTemplateLines_Overdue_Cancel_Projection()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, _, customer) = await client.ScorecardTenantAsync(
            factory,
            "Yeni Şablon Gecikme"
        );
        var (recurringQuote, recurring) = await RecurringJobAsync(client, owner, customer);
        var (manualQuote, manual) = await ManualJobAsync(client, owner, customer);

        // GECİKTİ: dönemi geçmiş BEKLİYOR satırlar (Ekim, Kasım); Aralık ve sonrası BEKLİYOR.
        Statuses(recurring)
            .ShouldBe([
                ("2026-10", "overdue"),
                ("2026-11", "overdue"),
                ("2026-12", "pending"),
                ("2027-01", "pending"),
                ("2027-02", "pending"),
                ("2027-03", "pending"),
            ]);
        recurring.JobLines()[0].GetProperty("overdueDays").GetInt32().ShouldBeGreaterThan(0);
        Statuses(manual).ShouldBe([("2026-10", "overdue"), ("2027-01", "pending")]);

        // Karne: geciken kart ve projeksiyonun planlı geliri bu satırları içerir.
        var scorecard = await client.ScorecardOkAsync(owner);
        Overdue(scorecard).ShouldBe(("2500", 3));
        Planned(scorecard).ShouldBe(["2500", "1000", "1000"]);

        // İptal: tahsil edilmemiş satırlar İPTAL görünür, karneden düşer; satırlar silinmez.
        var cancelledManual = await client.CancelJobOkAsync(
            owner,
            await client.JobOkAsync(owner, manualQuote.Id()),
            "Fesih"
        );
        Statuses(cancelledManual).ShouldBe([("2026-10", "cancelled"), ("2027-01", "cancelled")]);
        scorecard = await client.ScorecardOkAsync(owner);
        Overdue(scorecard).ShouldBe(("2000", 2));
        Planned(scorecard).ShouldBe(["1000", "1000", "1000"]);

        var cancelledRecurring = await client.CancelJobOkAsync(
            owner,
            await client.JobOkAsync(owner, recurringQuote.Id()),
            "Sözleşme feshedildi"
        );
        Statuses(cancelledRecurring).ShouldAllBe(s => s.Status == "cancelled");
        cancelledRecurring.JobLines().Length.ShouldBe(6);
        cancelledRecurring.Text("monthlyAmount").ShouldBe("1000.00");
        scorecard = await client.ScorecardOkAsync(owner);
        Overdue(scorecard).ShouldBe(("0", 0));
        Planned(scorecard).ShouldBe(["0", "0", "0"]);
        await factory.ShouldKeepContractSumAsync(tenant, recurring.JobId());
        await factory.ShouldKeepContractSumAsync(tenant, manual.JobId());
    }

    /// <summary>2026-10-05'te aylık tekrarlı kazanılmış iş: 6 ay × ₺1.000, Ekim–Mart.</summary>
    private static async Task<(JsonElement Quote, JsonElement Job)> RecurringJobAsync(
        HttpClient client,
        string owner,
        Guid customer
    )
    {
        var sent = await client.SentAsync(owner, customer, "Tekrarlı", WonDate, WonDate, "1.000");
        await client.WinOkAsync(owner, sent, WonDate, QuoteWinRequests.Recurring, 6, "2026-10");
        return (sent, await client.JobOkAsync(owner, sent.Id()));
    }

    /// <summary>2026-10-05'te elle kazanılmış iş: ₺2.000 = Ocak ₺1.500 + Ekim ₺500 (sırasız girilir).</summary>
    private static async Task<(JsonElement Quote, JsonElement Job)> ManualJobAsync(
        HttpClient client,
        string owner,
        Guid customer
    )
    {
        var sent = await client.SentAsync(owner, customer, "Elle", WonDate, WonDate, "2.000");
        await client.WinManualOkAsync(
            owner,
            sent,
            WonDate,
            ("2027-01", "1.500,00"),
            ("2026-10", "500,00")
        );
        return (sent, await client.JobOkAsync(owner, sent.Id()));
    }

    private static (string Period, string Status)[] Statuses(JsonElement job) =>
        [.. job.JobLines().Select(l => (l.Text("period"), l.Text("status")))];

    private static (string Whole, int Count) Overdue(JsonElement scorecard)
    {
        var card = scorecard.OverdueCard();
        return (card.Text("overdueWhole"), card.GetProperty("overdueCount").GetInt32());
    }

    private static string[] Planned(JsonElement scorecard) =>
        [.. scorecard.Projection().Select(m => m.Text("plannedWhole"))];
}
