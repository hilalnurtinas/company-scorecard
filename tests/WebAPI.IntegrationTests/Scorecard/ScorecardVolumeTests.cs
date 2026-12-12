using System.Diagnostics;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Expenses;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using Microsoft.EntityFrameworkCore;
using EventLogEntry = CompanyScorecard.Domain.EventLog.EventLogEntry;

namespace CompanyScorecard.WebAPI.IntegrationTests.Scorecard;

/// <summary>
/// Spec 0016 — AC-11, Constraints (performans): kurum başına 2.000 teklif, 5.000 tahsil edilmiş ve 2.000
/// bekleyen satır, 24 ay hedefi ve 10.000 olayla karne, ısınmadan sonra 2 sn'nin altında gelir (0015
/// <c>GetTargetYear_5000Collected_Under2s</c> deseni). Veri domain fabrikalarıyla, kiracı bağlamıyla yazılır.
/// Uygulamanın saati 2026-12-06 (İstanbul).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ScorecardVolumeTests(ApiFactory factory)
{
    private const int Jobs = 1_000;

    [Fact]
    public async Task GetScorecard_Volume_Under2s()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Karne Hacim {token}", UserRole.Owner);

        // 1.000 teklif + iş, her biri Temmuz 2026 – Ocak 2027 dönemli 7 satır (₺1.000,01).
        await factory.SeedJobsAsync(
            tenant,
            Jobs,
            7,
            new Period(2026, 7),
            i => $"Karne Hacim Müşterisi {i % 40:D2}",
            7_000.07m
        );
        var now = factory.Clock.GetUtcNow();
        var today = OrganizationClock.Today(now);
        var userId = tenant.UserId;
        var november = new Period(2026, 11);
        var january = new Period(2027, 1);
        var targetIndex = new Dictionary<Period, int>();
        var finalTargets = new Dictionary<Period, decimal>();
        await factory.WithTenantDbAsync(tenant, async db =>
        {
            var jobNumbers = await db.Jobs.ToDictionaryAsync(j => j.Id, j => j.Number);
            var events = 0;

            // 5.000 tahsil edilmiş satır (Temmuz–Ekim ve Aralık, döneminin ilk günü); Kasım (GECİKTİ) ve
            // Ocak (projeksiyon) dönemli 2.000 satır bekliyor.
            var lines = await db.RevenueLines.ToListAsync();
            lines.Count.ShouldBe(Jobs * 7);
            foreach (var line in lines.Where(l => l.Period != november && l.Period != january))
            {
                line.Collect(
                    line.Amount,
                    line.Period.FirstDay,
                    null,
                    userId,
                    now,
                    today,
                    new DateOnly(2026, 7, 1)
                );
                db.EventLog.Add(
                    EventLogEntry.LineCollected(
                        line,
                        jobNumbers[line.JobId],
                        null,
                        today,
                        userId,
                        now
                    )
                );
                events++;
            }

            // Tohum teklifleri (kazanılmış işlerin teklifleri, taslak) ve 1.000 açık (GÖNDERİLDİ) teklif.
            foreach (var quote in await db.Quotes.ToListAsync())
            {
                db.EventLog.Add(EventLogEntry.QuoteCreated(quote, userId, now));
                events++;
            }

            var customerId = await db.Customers.Select(c => c.Id).FirstAsync();
            for (var i = 1; i <= Jobs; i++)
            {
                var quote = Quote.Create(
                    tenant.OrganizationId,
                    new QuoteNumber(OrganizationClock.Year(now), Jobs + i),
                    customerId,
                    userId,
                    new QuoteContent(
                        $"Açık {i}",
                        new QuoteAmount(1_234.56m),
                        today.AddDays(-90),
                        null,
                        null
                    ),
                    now
                );
                db.Quotes.Add(quote);
                db.EventLog.Add(EventLogEntry.QuoteCreated(quote, userId, now));
                quote.Send(today.AddDays(-(i % 60)), now);
                db.EventLog.Add(
                    EventLogEntry.QuoteTransitioned(quote, QuoteStatus.Draft, userId, now)
                );
                events += 2;
            }

            // 24 ay hedefi (2026 ve 2027), toplam 2.000 değişiklik: tarihçe satırı ve olay.
            List<Target> targets = [];
            foreach (var year in new[] { 2026, 2027 })
            {
                for (var m = 1; m <= 12; m++)
                {
                    var target = Target.New(tenant.OrganizationId, year, TargetScope.Month, m, now);
                    targetIndex[new Period(year, m)] = targets.Count;
                    targets.Add(target);
                    db.Targets.Add(target);
                }
            }

            for (var k = 0; k < 2_000; k++)
            {
                var target = targets[k % targets.Count];
                var change = target.Set(new TargetAmount(100_000m + k), userId, today, now)!;
                db.TargetChanges.Add(change);
                db.EventLog.Add(EventLogEntry.TargetChanged(target, change));
                events++;
            }

            foreach (var (period, index) in targetIndex)
            {
                finalTargets[period] = targets[index].Amount!.Value;
            }

            events.ShouldBe(10_000);
            await db.SaveChangesAsync();
        });

        // Spec 0020 PB-2: 500 gider (Kasım–Mart, ayda 100 × ₺100,01) ve 50 süresiz tekrar kuralı (₺1.000).
        await factory.WithTenantDbAsync(tenant, async db =>
        {
            var category = await db.ExpenseCategories.Select(c => c.Id).FirstAsync();
            Period[] months =
            [
                new(2026, 11),
                new(2026, 12),
                new(2027, 1),
                new(2027, 2),
                new(2027, 3),
            ];
            for (var i = 0; i < 500; i++)
            {
                var period = months[i % months.Length];
                db.Expenses.Add(
                    Expense.Create(
                        tenant.OrganizationId,
                        period.FirstDay.AddDays(i % 28),
                        category,
                        100.01m,
                        null,
                        null,
                        now
                    )
                );
            }
            for (var i = 0; i < 50; i++)
            {
                db.ExpenseRecurrences.Add(
                    ExpenseRecurrence.Create(
                        tenant.OrganizationId,
                        new DateOnly(2026, 1, 1 + (i % 28)),
                        category,
                        1_000m,
                        null,
                        null,
                        now
                    )
                );
            }
            await db.SaveChangesAsync();
        });
        var owner = await client.TokenForAsync(factory, tenant);

        // Isınma.
        _ = await client.ScorecardOkAsync(owner);

        var stopwatch = Stopwatch.StartNew();
        var scorecard = await client.ScorecardOkAsync(owner);
        stopwatch.Stop();

        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(2));

        // 1.000 satır × ₺1.000,01 = ₺1.000.010 (Aralık tahsilatı, Kasım GECİKTİ, Ocak planlı gelir).
        scorecard.TargetCard().Text("actualWhole").ShouldBe("1000010");
        scorecard
            .TargetCard()
            .Text("targetWhole")
            .ShouldBe(ScorecardRequests.Amount(finalTargets[new Period(2026, 12)]));
        scorecard.OverdueCard().Text("overdueWhole").ShouldBe("1000010");
        scorecard.OverdueCard().GetProperty("overdueCount").GetInt32().ShouldBe(Jobs);
        scorecard.PipelineCard().GetProperty("openCount").GetInt32().ShouldBe(Jobs);
        scorecard.PipelineCard().Text("openTotalWhole").ShouldBe("1234560");
        scorecard.ProjectionMonth("2027-01").Text("plannedWhole").ShouldBe("1000010");
        scorecard.ProjectionMonth("2027-02").Text("plannedWhole").ShouldBe("0");
        scorecard
            .ChartMonths()
            .Select(m => m.Text("actualWhole"))
            .ShouldBe(["1000010", "1000010", "1000010", "1000010", "0", "1000010"]);

        // Gider: Aralık 100 × ₺100,01 = ₺10.001; Ocak 10.001 + 50 kural × ₺1.000 = ₺60.001.
        scorecard.IncomeCard().Text("expenseWhole").ShouldBe("10001");
        scorecard.IncomeCard().Text("netWhole").ShouldBe("990009");
        scorecard.ProjectionMonth("2027-01").Text("plannedExpenseWhole").ShouldBe("60001");
        scorecard.ProjectionMonth("2027-01").Text("netWhole").ShouldBe("940009");

        // Temmuz–Ekim geçmiş ay tahsilatı, Temmuz–Kasım geçmiş ay hedef değişikliği.
        scorecard
            .FlaggedPeriods()
            .ShouldBe(["2026-07", "2026-08", "2026-09", "2026-10", "2026-11"]);
    }
}
