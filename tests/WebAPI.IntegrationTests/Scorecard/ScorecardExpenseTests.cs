using System.Net;
using System.Text.Json;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Expenses;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Expenses;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;

namespace CompanyScorecard.WebAPI.IntegrationTests.Scorecard;

/// <summary>
/// Spec 0020 — karnede gider tarafı: CB-1 (gelir − gider: girilmiş giderler, öneriler girmez, negatif, gider
/// yok), CB-2 (gider dağılımı Giderler ekranının kategori özetiyle aynı), CB-3 (projeksiyonun planlı gideri:
/// girilmiş giderler + gidere dönmemiş etkin kurallar; net), CB-4 (geçmiş aya gider düzeltmesi grafikte işaret),
/// PB-2 (başka kurumun gideri karneye girmez). Uygulamanın saati 2026-12-06 (İstanbul); her test kendi kurumunda.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ScorecardExpenseTests(ApiFactory factory)
{
    [Fact]
    public async Task GetScorecard_IncomeCard_NetIsIncomeMinusEnteredExpenses()
    {
        using var client = factory.CreateClient();
        var (_, owner, finance, customer) = await client.ScorecardTenantAsync(
            factory,
            "Gelir Gider"
        );
        var (_, job) = await client.WonJobAsync(
            owner,
            customer,
            "Gelir gider",
            new DateOnly(2026, 11, 5),
            "300.000",
            2
        );
        await client.CollectOkAsync(
            finance,
            job.JobLines()[0].Id(),
            "135.000,00",
            new DateOnly(2026, 12, 3)
        );
        var categories = await client.CategoryIdsAsync(owner);

        // Kasım'da başlayan tekrar kuralı Aralık'a öneri üretir; öneri gider sayılmaz.
        _ = await client.CreateOkAsync(
            owner,
            "2026-11-10",
            categories["Ofis ve operasyon"],
            "46.000,00",
            "Ofis kirası",
            repeat: true
        );
        _ = await client.CreateOkAsync(
            owner,
            "2026-12-02",
            categories["Personel"],
            "310.000,40",
            "Aralık maaşları"
        );
        _ = await client.CreateOkAsync(owner, "2026-12-04", categories["Pazarlama"], "30.000,20");
        _ = await client.CreateOkAsync(owner, "2026-12-05", categories["Pazarlama"], "0,10");

        var scorecard = await client.ScorecardOkAsync(owner);
        var income = scorecard.IncomeCard();

        // Gider 340.000,70 → 340.001; net 135.000 − 340.000,70 = −205.000,70 → −205.001 (AwayFromZero).
        income.Text("incomeWhole").ShouldBe("135000");
        income.Text("expenseWhole").ShouldBe("340001");
        income.Text("netWhole").ShouldBe("-205001");
        income.GetProperty("hasExpenses").GetBoolean().ShouldBeTrue();

        // CB-2: dağılım Giderler ekranının kategori özetiyle aynı (tutar ve pay), büyükten küçüğe.
        var month = await client.MonthOkAsync(owner, "2026-12");
        var expected = month
            .Items("byCategory")
            .Select(c =>
                (
                    c.Str("categoryName"),
                    c.Str("amountWhole"),
                    c.GetProperty("sharePercent").GetInt32()
                )
            )
            .ToArray();
        var distribution = scorecard
            .GetProperty("expenses")
            .EnumerateArray()
            .Select(c =>
                (
                    c.Text("categoryName"),
                    c.Text("amountWhole"),
                    c.GetProperty("sharePercent").GetInt32()
                )
            )
            .ToArray();
        distribution.ShouldBe(expected);
        distribution.ShouldBe([("Personel", "310000", 91), ("Pazarlama", "30000", 8)]);
    }

    [Fact]
    public async Task GetScorecard_NoExpensesThisMonth_ExpenseZeroAndOtherTenantIgnored()
    {
        using var client = factory.CreateClient();
        var (_, owner, finance, customer) = await client.ScorecardTenantAsync(factory, "Gider Yok");
        var (_, job) = await client.WonJobAsync(
            owner,
            customer,
            "Gider yok",
            new DateOnly(2026, 11, 5),
            "100.000",
            1
        );
        await client.CollectOkAsync(
            finance,
            job.JobLines()[0].Id(),
            "100.000,00",
            new DateOnly(2026, 12, 1)
        );

        // Kasım'ın gideri bu ayın gideri değildir.
        var categories = await client.CategoryIdsAsync(owner);
        _ = await client.CreateOkAsync(owner, "2026-11-30", categories["Personel"], "5.000,00");

        // Başka kurumun Aralık gideri bu kurumun karnesine girmez (PB-2).
        var (_, other) = await client.ExpenseTenantAsync(factory, "Karne Başka Kurum Gideri");
        var otherCategories = await client.CategoryIdsAsync(other);
        _ = await client.CreateOkAsync(
            other,
            "2026-12-03",
            otherCategories["Personel"],
            "999.999,00",
            repeat: true
        );

        var scorecard = await client.ScorecardOkAsync(owner);
        var income = scorecard.IncomeCard();
        income.Text("expenseWhole").ShouldBe("0");
        income.Text("netWhole").ShouldBe("100000");
        income.GetProperty("hasExpenses").GetBoolean().ShouldBeFalse();
        scorecard.GetProperty("expenses").GetArrayLength().ShouldBe(0);
        scorecard.Projection().Select(m => m.Text("plannedExpenseWhole")).ShouldBe(["0", "0", "0"]);
    }

    [Fact]
    public async Task GetScorecard_Projection_EnteredExpensesPlusPendingRules()
    {
        using var client = factory.CreateClient();
        var (_, owner, _, customer) = await client.ScorecardTenantAsync(
            factory,
            "Gider Projeksiyon"
        );
        var (_, _) = await client.WonJobAsync(
            owner,
            customer,
            "Gider projeksiyon",
            new DateOnly(2026, 12, 1),
            "150.000",
            3,
            "2027-01"
        );
        var categories = await client.CategoryIdsAsync(owner);

        // Süresiz kural (Kasım'dan): her ileri ay 46.000.
        _ = await client.CreateOkAsync(
            owner,
            "2026-11-10",
            categories["Ofis ve operasyon"],
            "46.000,00",
            repeat: true
        );

        // Ocak'ta biten kural: yalnız Ocak'ta 10.000.
        _ = await client.CreateOkAsync(
            owner,
            "2026-12-01",
            categories["Pazarlama"],
            "10.000,00",
            repeat: true,
            endPeriod: "2027-01"
        );

        // Ocak'tan başlayan kural: Ocak'ın gideri girilmiş (kuraldan), Şubat ve Mart kuraldan.
        _ = await client.CreateOkAsync(
            owner,
            "2027-01-05",
            categories["Taşeron / dış hizmet"],
            "20.000,00",
            repeat: true
        );

        // Şubat'a elle girilmiş gider (kural dışı), kuruşlu.
        _ = await client.CreateOkAsync(owner, "2027-02-15", categories["Personel"], "5.000,50");

        var scorecard = await client.ScorecardOkAsync(owner);
        scorecard.Projection().Periods().ShouldBe(["2027-01", "2027-02", "2027-03"]);

        // Ocak 46.000 + 10.000 + 20.000 (girilmiş, kural ikinci kez sayılmaz) = 76.000.
        var january = scorecard.ProjectionMonth("2027-01");
        january.Text("plannedWhole").ShouldBe("50000");
        january.Text("plannedExpenseWhole").ShouldBe("76000");
        january.Text("netWhole").ShouldBe("-26000");

        // Şubat 46.000 + 20.000 + 5.000,50 = 71.000,50 → 71.001; net 50.000 − 71.000,50 = −21.000,50 → −21.001.
        var february = scorecard.ProjectionMonth("2027-02");
        february.Text("plannedExpenseWhole").ShouldBe("71001");
        february.Text("netWhole").ShouldBe("-21001");

        // Mart 46.000 + 20.000 = 66.000; Hedef ve Fark planlı gelire göre (PB-1): hedef yok → alan yok.
        var march = scorecard.ProjectionMonth("2027-03");
        march.Text("plannedExpenseWhole").ShouldBe("66000");
        march.Text("netWhole").ShouldBe("-16000");
        march.TryGetProperty("differenceWhole", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task GetScorecard_PastMonthExpenseCorrection_FlagsMonth()
    {
        using var client = factory.CreateClient();
        var (_, owner) = await client.ExpenseTenantAsync(
            factory,
            "Karne Gider Geçmiş Ay",
            UserRole.Owner
        );
        var categories = await client.CategoryIdsAsync(owner);
        var personnel = categories["Personel"];

        // Bu ayın gideri işaret koymaz.
        var december = await client.CreateOkAsync(owner, "2026-12-02", personnel, "1.000,00");
        (await client.ScorecardOkAsync(owner)).FlaggedPeriods().ShouldBeEmpty();

        // Geçmiş aya ekleme: Kasım.
        _ = await client.CreateOkAsync(owner, "2026-11-20", personnel, "1.000,00");
        (await client.ScorecardOkAsync(owner)).FlaggedPeriods().ShouldBe(["2026-11"]);

        // Bu aydan Ağustos'a değiştirme: yalnız Ağustos (Aralık bu ay, işaretlenmez).
        using (
            var response = await client.UpdateAsync(
                owner,
                december.Id(),
                "2026-08-14",
                personnel,
                "1.000,00",
                null,
                december.Ver()
            )
        )
        {
            response.StatusCode.ShouldBe(
                HttpStatusCode.OK,
                await response.Content.ReadAsStringAsync()
            );
        }
        (await client.ScorecardOkAsync(owner)).FlaggedPeriods().ShouldBe(["2026-08", "2026-11"]);

        // Pencere dışı (Haziran) işaretlenmez; değiştirmede eski ay da işaretlenir (Haziran → Eylül: Eylül).
        var june = await client.CreateOkAsync(owner, "2026-06-10", personnel, "2.000,00");
        using (
            var response = await client.UpdateAsync(
                owner,
                june.Id(),
                "2026-09-10",
                personnel,
                "2.000,00",
                null,
                june.Ver()
            )
        )
        {
            response.StatusCode.ShouldBe(
                HttpStatusCode.OK,
                await response.Content.ReadAsStringAsync()
            );
        }
        (await client.ScorecardOkAsync(owner))
            .FlaggedPeriods()
            .ShouldBe(["2026-08", "2026-09", "2026-11"]);
    }

    [Fact]
    public async Task GetScorecard_PastMonthExpenseChangeAndDelete_FlagPreviousMonth()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.ExpenseTenantAsync(
            factory,
            "Karne Gider Eski Ay",
            UserRole.Owner
        );
        var personnel = (await client.CategoryIdsAsync(owner))["Personel"];

        // Ay kendi ayıyken girilmiş giderler (olaysız, işaretsiz): Ekim ve Eylül.
        await factory.WithTenantDbAsync(tenant, async db =>
        {
            var now = factory.Clock.GetUtcNow();
            db.Expenses.Add(
                Expense.Create(
                    tenant.OrganizationId,
                    new DateOnly(2026, 10, 3),
                    personnel,
                    500m,
                    null,
                    null,
                    now
                )
            );
            db.Expenses.Add(
                Expense.Create(
                    tenant.OrganizationId,
                    new DateOnly(2026, 9, 7),
                    personnel,
                    700m,
                    null,
                    null,
                    now
                )
            );
            await db.SaveChangesAsync();
        });
        (await client.ScorecardOkAsync(owner)).FlaggedPeriods().ShouldBeEmpty();

        // Ekim → bu ay: işareti yalnız değiştirmenin eski ayı koyar. Eylül'ün silinmesi Eylül'ü işaretler.
        var october = (await client.MonthOkAsync(owner, "2026-10")).Items("expenses").Single();
        _ = await client.UpdateOkAsync(owner, october, "2026-12-03");
        var september = (await client.MonthOkAsync(owner, "2026-09")).Items("expenses").Single();
        using (var response = await client.DeleteAsync(owner, september.Id(), september.Ver()))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        (await client.ScorecardOkAsync(owner)).FlaggedPeriods().ShouldBe(["2026-09", "2026-10"]);
        (await factory.ExpenseEventsAsync(tenant))
            .Select(e => e.Type)
            .ShouldBe([EventLogType.ExpenseChanged, EventLogType.ExpenseDeleted]);
    }
}

file static class ScorecardExpenseRequests
{
    /// <summary>Gideri yalnız tarihini değiştirerek günceller; yeni hâlini döner.</summary>
    public static async Task<JsonElement> UpdateOkAsync(
        this HttpClient client,
        string token,
        JsonElement expense,
        string date
    )
    {
        using var response = await client.UpdateAsync(
            token,
            expense.Id(),
            date,
            expense.GetProperty("categoryId").GetGuid(),
            expense.Str("amount").Replace('.', ','),
            null,
            expense.Ver()
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await Customers.CustomerRequests.ReadElementAsync(response);
    }
}
