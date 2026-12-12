using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using CompanyScorecard.WebAPI.IntegrationTests.Targets;

namespace CompanyScorecard.WebAPI.IntegrationTests.Scorecard;

/// <summary>
/// Spec 0016 — son 6 ay grafiği ve ileri 3 ay projeksiyonu: AC-5 (eskiden yeniye, Hedefler ekranıyla aynı
/// değerler, hedefsiz ay hedef taşımaz; 1 Ocak 2027 00:30 İstanbul penceresi), AC-6 ("Geçmiş ay değişti"
/// kaynakları), AC-7 (planlı gelir yalnız o dönemin BEKLİYOR satırları; fark ve yön; kuruşlu toplam kuruşsuz
/// <see cref="MidpointRounding.AwayFromZero"/>). Uygulamanın saati 2026-12-06 (İstanbul).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ScorecardChartTests(ApiFactory factory)
{
    /// <summary>Plan R1: grafiğin ay hedefi ve gerçekleşmesi Hedefler ekranının yıl tablosuyla aynıdır.</summary>
    [Fact]
    public async Task Scorecard_MonthsMatchTargetYear()
    {
        using var client = factory.CreateClient();
        var (_, owner, finance, customer) = await client.ScorecardTenantAsync(factory, "Grafik");
        _ = await client.SetTargetOkAsync(owner, 2026, TargetScope.Month, 7, "300.000");
        _ = await client.SetTargetOkAsync(owner, 2026, TargetScope.Month, 9, "350.000");
        _ = await client.SetTargetOkAsync(owner, 2026, TargetScope.Month, 12, "450.000");
        _ = await client.SetTargetOkAsync(owner, 2026, TargetScope.Month, 6, "250.000");
        _ = await client.SetTargetOkAsync(owner, 2026, TargetScope.Quarter, 3, "999.000");
        _ = await client.SetTargetOkAsync(owner, 2027, TargetScope.Month, 1, "500.000");
        _ = await client.SetTargetOkAsync(owner, 2027, TargetScope.Month, 2, "520.000");

        // Temmuz–Aralık dönemli altı satır, her biri ₺1.000.
        var (_, job) = await client.WonJobAsync(
            owner,
            customer,
            "Grafik",
            new DateOnly(2026, 6, 1),
            "6.000",
            6,
            "2026-07"
        );
        var lines = job.JobLines();
        await client.CollectOkAsync(finance, lines[1].Id(), "1.000,00", new DateOnly(2026, 8, 10));
        await client.CollectOkAsync(finance, lines[4].Id(), "100,50", new DateOnly(2026, 11, 20));
        await client.CollectOkAsync(finance, lines[5].Id(), "1.000,00", new DateOnly(2026, 12, 2));
        await client.CollectOkAsync(finance, lines[0].Id(), "500,00", new DateOnly(2026, 12, 1));
        await client.CollectOkAsync(finance, lines[2].Id(), "250,00", new DateOnly(2026, 6, 15));

        var scorecard = await client.ScorecardOkAsync(finance);
        var months = scorecard.ChartMonths();
        months
            .Periods()
            .ShouldBe(["2026-07", "2026-08", "2026-09", "2026-10", "2026-11", "2026-12"]);

        var year = await client.TargetYearOkAsync(finance, 2026);
        foreach (var month in months)
        {
            var index = int.Parse(
                month.Text("period")[5..],
                System.Globalization.CultureInfo.InvariantCulture
            );
            var sheet = year.Month(index);
            month.Optional("targetWhole").ShouldBe(sheet.Optional("target"), $"ay {index} hedef");
            month.Text("actualWhole").ShouldBe(sheet.Text("actual"), $"ay {index} gerçekleşme");
        }

        // Bilinen değerler: hedefsiz ay hedef taşımaz; gerçekleşmesi olmayan ay ₺0; kuruşlu toplam kuruşsuz.
        months
            .Select(m => m.Optional("targetWhole"))
            .ShouldBe(["300000", null, "350000", null, null, "450000"]);
        months.Select(m => m.Text("actualWhole")).ShouldBe(["0", "1000", "0", "0", "101", "1500"]);
        scorecard
            .ChartMonth("2026-10")
            .PropertyNames()
            .ShouldBe(["actualWhole", "pastMonthChanged", "period"]);

        // Projeksiyonun hedefleri de Hedefler ekranındaki ay hedefleridir.
        var next = await client.TargetYearOkAsync(finance, 2027);
        var projection = scorecard.Projection();
        projection.Periods().ShouldBe(["2027-01", "2027-02", "2027-03"]);
        for (var m = 1; m <= 3; m++)
        {
            projection[m - 1].Optional("targetWhole").ShouldBe(next.Month(m).Optional("target"));
        }

        projection.Select(p => p.Optional("targetWhole")).ShouldBe(["500000", "520000", null]);
    }

    [Fact]
    public async Task GetScorecard_Window_IstanbulNewYear()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, _, customer) = await client.ScorecardTenantAsync(factory, "Yılbaşı");
        _ = await client.SetTargetOkAsync(owner, 2026, TargetScope.Month, 7, "100.000");
        _ = await client.SetTargetOkAsync(owner, 2026, TargetScope.Month, 8, "200.000");
        _ = await client.SetTargetOkAsync(owner, 2027, TargetScope.Month, 1, "500.000");
        _ = await client.SetTargetOkAsync(owner, 2027, TargetScope.Month, 2, "520.000");
        _ = await client.SetTargetOkAsync(owner, 2027, TargetScope.Month, 4, "540.000");
        _ = await client.WonJobAsync(
            owner,
            customer,
            "Şubat",
            new DateOnly(2026, 12, 1),
            "50.000",
            1,
            "2027-02"
        );

        // 2026-12-31T21:30Z = 1 Ocak 2027 00:30 İstanbul.
        await using (
            var newYear = factory.AtInstant(
                new DateTimeOffset(2026, 12, 31, 21, 30, 0, TimeSpan.Zero)
            )
        )
        {
            using var app = newYear.CreateClient();
            var scorecard = await app.ScorecardOkAsync(await app.TokenForAsync(factory, tenant));
            scorecard.Text("month").ShouldBe("2027-01");
            scorecard
                .ChartMonths()
                .Periods()
                .ShouldBe(["2026-08", "2026-09", "2026-10", "2026-11", "2026-12", "2027-01"]);
            scorecard.ChartMonth("2026-08").Text("targetWhole").ShouldBe("200000");
            scorecard.ChartMonth("2027-01").Text("targetWhole").ShouldBe("500000");
            scorecard.TargetCard().Text("targetWhole").ShouldBe("500000");
            scorecard.Projection().Periods().ShouldBe(["2027-02", "2027-03", "2027-04"]);
            scorecard.ProjectionMonth("2027-02").Text("targetWhole").ShouldBe("520000");
            scorecard.ProjectionMonth("2027-02").Text("plannedWhole").ShouldBe("50000");
            scorecard.ProjectionMonth("2027-03").Has("targetWhole").ShouldBeFalse();
            scorecard.ProjectionMonth("2027-04").Text("targetWhole").ShouldBe("540000");
        }

        // 2026-12-31T20:59Z = 31 Aralık 2026 23:59 İstanbul: hâlâ Aralık.
        await using var lastMinute = factory.AtInstant(
            new DateTimeOffset(2026, 12, 31, 20, 59, 0, TimeSpan.Zero)
        );
        using var december = lastMinute.CreateClient();
        var before = await december.ScorecardOkAsync(await december.TokenForAsync(factory, tenant));
        before.Text("month").ShouldBe("2026-12");
        before
            .ChartMonths()
            .Periods()
            .ShouldBe(["2026-07", "2026-08", "2026-09", "2026-10", "2026-11", "2026-12"]);
        before.ChartMonth("2026-07").Text("targetWhole").ShouldBe("100000");
        before.Projection().Periods().ShouldBe(["2027-01", "2027-02", "2027-03"]);
        before.ProjectionMonth("2027-01").Text("targetWhole").ShouldBe("500000");
    }

    /// <summary>
    /// Req 8, BR-12: geçmiş aya tarihlenen tahsilat, tahsilatı geri alma ve ay hedefi değişikliği ayı işaretler
    /// (tahsilatta tahsilat tarihinin ayı, hedefte dönemi); bu ayın kendi tahsilatı ve elle çeyrek hedefi
    /// (geçmiş 3. çeyrek dahil) işaretlemez; işaretsiz aylarda etiket yoktur.
    /// </summary>
    [Theory]
    [InlineData("collection", "2026-11")]
    [InlineData("reversal", "2026-11")]
    [InlineData("monthTarget", "2026-11")]
    [InlineData("thisMonthCollection", null)]
    [InlineData("manualQuarter", null)]
    public async Task GetScorecard_PastMonthFlag_Sources(string source, string? flagged)
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.ScorecardTenantAsync(
            factory,
            "İşaret " + source
        );
        var (_, job) = await client.WonJobAsync(
            owner,
            customer,
            "İşaret",
            new DateOnly(2026, 10, 5),
            "3.000",
            3,
            "2026-10"
        );
        var line = job.JobLines()[0].Id();
        (await client.ScorecardOkAsync(owner)).FlaggedPeriods().ShouldBeEmpty();

        switch (source)
        {
            case "collection":
                // Kısmi tahsilat: tahsilat ve bölme olayı; ay tahsilat tarihinin ayıdır.
                await client.CollectOkAsync(finance, line, "500,00", new DateOnly(2026, 11, 20));
                break;

            case "reversal":
            {
                // Kasım'da (o gün bu ay) tahsil edildi — geçmiş ay düzeltmesi değil; Aralık'ta geri alındı.
                await using var november = factory.AtInstant(
                    new DateTimeOffset(2026, 11, 25, 9, 0, 0, TimeSpan.Zero)
                );
                using var app = november.CreateClient();
                var session = await app.TokenForAsync(
                    factory,
                    await factory.AddUserAsync(
                        tenant,
                        $"Kasım Finans {CustomerRequests.NewToken()}",
                        Domain.Users.UserRole.Finance
                    )
                );
                await app.CollectOkAsync(session, line, "1.000,00", new DateOnly(2026, 11, 20));
                (await factory.LineEventsAsync(tenant, line))
                    .Single(e => e.Type == EventLogType.Collected)
                    .PastMonthCorrection.ShouldBe(false);
                await client.ReverseOkAsync(finance, line, "Yanlış tahsilat");
                break;
            }

            case "monthTarget":
                _ = await client.SetTargetOkAsync(owner, 2026, TargetScope.Month, 11, "100.000");
                break;

            case "thisMonthCollection":
                await client.CollectOkAsync(finance, line, "1.000,00", new DateOnly(2026, 12, 2));
                break;

            case "manualQuarter":
            {
                _ = await client.SetTargetOkAsync(owner, 2026, TargetScope.Quarter, 3, "900.000");
                _ = await client.SetTargetOkAsync(owner, 2026, TargetScope.Quarter, 4, "1.200.000");

                // 3. çeyrek geçmiş dönemdir: olay geçmiş ay işaretli ve dönemi (Eylül) pencerede — yine de
                // ay işareti koymaz.
                var events = await factory.TargetEventsAsync(tenant);
                var third = events.Single(e => e.Period == new Domain.Common.Period(2026, 9));
                third.TargetScope.ShouldBe(TargetScope.Quarter);
                third.PastMonthCorrection.ShouldBe(true);
                break;
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(source), source, null);
        }

        var scorecard = await client.ScorecardOkAsync(owner);
        scorecard.FlaggedPeriods().ShouldBe(flagged is null ? [] : [flagged]);
    }

    [Fact]
    public async Task GetScorecard_Projection_PendingOnly()
    {
        using var client = factory.CreateClient();
        var (_, owner, finance, customer) = await client.ScorecardTenantAsync(
            factory,
            "Projeksiyon"
        );
        var wonDate = new DateOnly(2026, 12, 1);

        // Ocak, Şubat, Mart dönemli üç satır, her biri ₺80.000,50.
        var (_, job) = await client.WonJobAsync(
            owner,
            customer,
            "Üç ay",
            wonDate,
            "240.001,50",
            3,
            "2027-01"
        );
        _ = await client.WonJobAsync(owner, customer, "Ocak", wonDate, "19.999,50", 1, "2027-01");
        _ = await client.WonJobAsync(owner, customer, "Nisan", wonDate, "7.000", 1, "2027-04");

        // Gecikmiş (Ekim, Kasım) ve bu ayın satırları projeksiyona girmez.
        _ = await client.WonJobAsync(
            owner,
            customer,
            "Geçmiş",
            new DateOnly(2026, 10, 5),
            "9.000",
            3,
            "2026-10"
        );

        // Şubat satırının ₺30.000'i tahsil edildi: tahsil edilen kısım girmez, kalan ₺50.000,50 girer.
        await client.CollectOkAsync(
            finance,
            job.JobLines()[1].Id(),
            "30.000,00",
            new DateOnly(2026, 12, 4)
        );
        _ = await client.SetTargetOkAsync(owner, 2027, TargetScope.Month, 1, "100.000");
        _ = await client.SetTargetOkAsync(owner, 2027, TargetScope.Month, 2, "130.000");

        var scorecard = await client.ScorecardOkAsync(owner);
        scorecard.Projection().Periods().ShouldBe(["2027-01", "2027-02", "2027-03"]);

        // Ocak: ₺80.000,50 + ₺19.999,50 = ₺100.000 → hedefe eşit, fark 0.
        var january = scorecard.ProjectionMonth("2027-01");
        january.Text("plannedWhole").ShouldBe("100000");
        january.Text("targetWhole").ShouldBe("100000");
        january.Text("differenceWhole").ShouldBe("0");
        january.Text("differenceDirection").ShouldBe("equal");

        // Şubat: ₺50.000,50 → ₺50.001; ₺130.000 − ₺50.000,50 = ₺79.999,50 → ₺80.000 eksik.
        var february = scorecard.ProjectionMonth("2027-02");
        february.Text("plannedWhole").ShouldBe("50001");
        february.Text("targetWhole").ShouldBe("130000");
        february.Text("differenceWhole").ShouldBe("80000");
        february.Text("differenceDirection").ShouldBe("short");

        // Mart: hedef yok → fark ve yön yok.
        var march = scorecard.ProjectionMonth("2027-03");
        march
            .PropertyNames()
            .ShouldBe(["netWhole", "period", "plannedExpenseWhole", "plannedWhole"]);
        march.Text("plannedWhole").ShouldBe("80001");

        // Mart hedefi ₺60.000: ₺80.000,50 − ₺60.000 = ₺20.000,50 → ₺20.001 fazla.
        _ = await client.SetTargetOkAsync(owner, 2027, TargetScope.Month, 3, "60.000");
        march = (await client.ScorecardOkAsync(owner)).ProjectionMonth("2027-03");
        march.Text("targetWhole").ShouldBe("60000");
        march.Text("differenceWhole").ShouldBe("20001");
        march.Text("differenceDirection").ShouldBe("over");
    }
}
