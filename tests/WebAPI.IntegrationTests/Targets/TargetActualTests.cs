using System.Diagnostics;
using System.Text.Json;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Targets;

/// <summary>
/// Spec 0015 — AC-6 (BR-9, nakit esası; değişmez 1, 4): ayın gerçekleşmesi tahsilat tarihi o ayda olan geçerli
/// tahsilatların toplamıdır (satırın dönemi değil); geri alınmış tahsilat sayılmaz; seçili yılda bu aydan
/// sonraki aylar yok (gelecek yılda hiçbiri), diğerleri ₺0 dahil tutar; önceki yılın sütunu her ay tutar;
/// çeyrek ve yıl gösterilen ayların toplamı. Kuruşlu toplamlar kuruşsuz yazılır
/// (<see cref="MidpointRounding.AwayFromZero"/>). Collections'ın aylık özetiyle aynı tutar. Uygulamanın saati
/// 2026-12-06 (İstanbul).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class TargetActualTests(ApiFactory factory)
{
    private static readonly DateOnly WonDate = new(2026, 11, 5);

    [Fact]
    public async Task GetTargetYear_ActualFromCollections()
    {
        using var client = factory.CreateClient();
        var (_, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Hedef Gerçekleşme"
        );
        var (_, job) = await client.WonJobAsync(
            owner,
            customer,
            "Gerçekleşme",
            WonDate,
            "3.000",
            3
        );
        var lines = job.JobLines();

        // Kasım dönemli satır Kasım'da; Ocak 2027 dönemli satırın kısmı Aralık'ta tahsil edilir — ay tahsilat
        // tarihinindir.
        await client.CollectOkAsync(finance, lines[0].Id(), "1.000,00", new DateOnly(2026, 11, 20));
        await client.CollectOkAsync(finance, lines[2].Id(), "250,50", new DateOnly(2026, 12, 3));

        var year = await client.TargetYearOkAsync(finance, 2026);
        for (var m = 1; m <= 10; m++)
        {
            year.Month(m).Text("actual").ShouldBe("0", $"ay {m}");
        }

        year.Month(11).Text("actual").ShouldBe("1000");
        year.Month(12).Text("actual").ShouldBe("251");
        AllPreviousYearZero(year);
        year.Quarter(1).Text("actual").ShouldBe("0");
        year.Quarter(3).Text("actual").ShouldBe("0");
        year.Quarter(4).Text("actual").ShouldBe("1251");
        year.YearTotal().Text("actual").ShouldBe("1251");
        year.YearTotal().Text("previousYearActual").ShouldBe("0");

        // Gelecek yıl: seçili yılın gerçekleşmesi hiç yok; önceki yıl (2026) her ay tutar.
        var next = await client.TargetYearOkAsync(owner, 2027);
        for (var m = 1; m <= 12; m++)
        {
            next.Month(m).Optional("actual").ShouldBeNull($"ay {m}");
        }

        foreach (var quarter in next.GetProperty("quarters").EnumerateArray())
        {
            quarter.Optional("actual").ShouldBeNull();
        }

        next.YearTotal().Optional("actual").ShouldBeNull();
        next.Month(10).Text("previousYearActual").ShouldBe("0");
        next.Month(11).Text("previousYearActual").ShouldBe("1000");
        next.Month(12).Text("previousYearActual").ShouldBe("251");
        next.Quarter(4).Text("previousYearActual").ShouldBe("1251");
        next.YearTotal().Text("previousYearActual").ShouldBe("1251");

        // Geçen yıl: her ay gösterilir (₺0).
        var last = await client.TargetYearOkAsync(owner, 2025);
        last.Month(12).Text("actual").ShouldBe("0");
        last.YearTotal().Text("actual").ShouldBe("0");
        AllPreviousYearZero(last);

        // Panel aynı tutarları taşır.
        var december = await client.TargetDetailOkAsync(finance, 2026, TargetScope.Month, 12);
        december.Text("actual").ShouldBe("251");
        december.Text("previousYearActual").ShouldBe("0");
        (await client.TargetDetailOkAsync(owner, 2026, TargetScope.Quarter, 4))
            .Text("actual")
            .ShouldBe("1251");
        var nextDecember = await client.TargetDetailOkAsync(owner, 2027, TargetScope.Month, 12);
        nextDecember.Optional("actual").ShouldBeNull();
        nextDecember.Text("previousYearActual").ShouldBe("251");
    }

    /// <summary>
    /// Plan R2: hedef ekranının ay gerçekleşmesi, Collections özetinin bu ay tahsil edilen tutarıyla
    /// (<c>collectedWhole</c>) aynıdır — Aralık'ta ve (saati Kasım'a ayarlı uygulamada) Kasım'da.
    /// </summary>
    [Fact]
    public async Task TargetActual_MatchesCollectionSummary()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Hedef Özet"
        );
        var (_, job) = await client.WonJobAsync(owner, customer, "Özet", WonDate, "3.001,50", 3);
        var lines = job.JobLines();
        var today = factory.Today();
        await client.CollectOkAsync(finance, lines[0].Id(), "1.000,50", today);
        await client.CollectOkAsync(finance, lines[1].Id(), "500,25", today);
        await client.CollectOkAsync(finance, lines[2].Id(), "200,25", new DateOnly(2026, 11, 20));

        var summary = await client.CollectionSummaryOkAsync(finance);
        summary.Text("collectedWhole").ShouldBe("1501");
        (await client.TargetYearOkAsync(finance))
            .Month(12)
            .Text("actual")
            .ShouldBe(summary.Text("collectedWhole"));

        await using var november = factory.AtInstant(
            new DateTimeOffset(2026, 11, 25, 9, 0, 0, TimeSpan.Zero)
        );
        using var app = november.CreateClient();
        var session = await app.TokenForAsync(factory, tenant);
        var novemberSummary = await app.CollectionSummaryOkAsync(session);
        novemberSummary.Text("collectedWhole").ShouldBe("200");
        var sheet = await app.TargetYearOkAsync(session);
        sheet.Month(11).Text("actual").ShouldBe(novemberSummary.Text("collectedWhole"));
        sheet.Month(12).Optional("actual").ShouldBeNull();
    }

    [Fact]
    public async Task GetTargetYear_ReversedCollectionNotCounted()
    {
        using var client = factory.CreateClient();
        var (_, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Hedef Geri Alma"
        );
        var (_, job) = await client.WonJobAsync(owner, customer, "Geri alma", WonDate, "3.000", 3);
        var lines = job.JobLines();
        await client.CollectOkAsync(finance, lines[0].Id(), "1.000,00", new DateOnly(2026, 11, 20));
        await client.CollectOkAsync(finance, lines[1].Id(), "1.000,00", factory.Today());
        var before = await client.TargetYearOkAsync(owner);
        before.Month(11).Text("actual").ShouldBe("1000");
        before.Month(12).Text("actual").ShouldBe("1000");
        before.YearTotal().Text("actual").ShouldBe("2000");

        await client.ReverseOkAsync(finance, lines[0].Id(), "Yanlış tahsilat");
        var afterFirst = await client.TargetYearOkAsync(owner);
        afterFirst.Month(11).Text("actual").ShouldBe("0");
        afterFirst.Month(12).Text("actual").ShouldBe("1000");
        afterFirst.Quarter(4).Text("actual").ShouldBe("1000");
        afterFirst.YearTotal().Text("actual").ShouldBe("1000");

        await client.ReverseOkAsync(finance, lines[1].Id(), "Yanlış tahsilat");
        var afterBoth = await client.TargetYearOkAsync(owner);
        afterBoth.Month(12).Text("actual").ShouldBe("0");
        afterBoth.Quarter(4).Text("actual").ShouldBe("0");
        afterBoth.YearTotal().Text("actual").ShouldBe("0");
        (await client.TargetYearOkAsync(owner, 2027))
            .YearTotal()
            .Text("previousYearActual")
            .ShouldBe("0");
    }

    /// <summary>
    /// Review round 1 F-1 (`docs/domain.md` BR-15): çeyrek ve yıl gerçekleşmesi, gösterilen (yuvarlanmış) ay
    /// tutarlarının toplamı değil, kuruşlu toplamın yuvarlamasıdır (<see cref="MidpointRounding.AwayFromZero"/>;
    /// Collections özetiyle aynı kural). Kasım ₺100,50 + Aralık ₺100,50: aylar ₺101 + ₺101, çeyrek ₺201.
    /// </summary>
    [Fact]
    public async Task GetTargetYear_QuarterActual_RoundsCentSum()
    {
        using var client = factory.CreateClient();
        var (_, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Hedef Kuruş Toplamı"
        );
        var (_, job) = await client.WonJobAsync(owner, customer, "Kuruş", WonDate, "3.000", 3);
        var lines = job.JobLines();
        await client.CollectOkAsync(finance, lines[0].Id(), "100,50", new DateOnly(2026, 11, 20));
        await client.CollectOkAsync(finance, lines[1].Id(), "100,50", new DateOnly(2026, 12, 3));

        var year = await client.TargetYearOkAsync(finance, 2026);
        year.Month(11).Text("actual").ShouldBe("101");
        year.Month(12).Text("actual").ShouldBe("101");
        year.Quarter(4).Text("actual").ShouldBe("201");
        year.YearTotal().Text("actual").ShouldBe("201");
        (await client.TargetDetailOkAsync(finance, 2026, TargetScope.Quarter, 4))
            .Text("actual")
            .ShouldBe("201");
    }

    /// <summary>
    /// Review round 1 F-2 (spec Constraints, performans): 5.000 tahsil edilmiş satırlı kurumda yılın tablosu ve
    /// bir dönemin paneli, ısınmadan sonra 2 sn'nin altında gelir (0012 `ListRevenueLines_5000Lines_Under2s`
    /// deseni). Satırlar Haziran 2025 – Mayıs 2026 dönemli, her biri döneminin ilk günü tahsil edilmiş.
    /// </summary>
    [Fact]
    public async Task GetTargetYear_5000Collected_Under2s()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Hedef Performans {token}", UserRole.Owner);
        await factory.SeedJobsAsync(
            tenant,
            417,
            12,
            new Period(2025, 6),
            i => $"Hedef Performans Müşterisi {i % 40:D2}",
            12_000.12m
        );
        var now = factory.Clock.GetUtcNow();
        var today = OrganizationClock.Today(now);
        await factory.WithTenantDbAsync(tenant, async db =>
        {
            var lines = await db.RevenueLines.ToListAsync();
            lines.Count.ShouldBe(5004);
            foreach (var line in lines)
            {
                line.Collect(
                    line.Amount,
                    line.Period.FirstDay,
                    null,
                    tenant.UserId,
                    now,
                    today,
                    new DateOnly(2025, 6, 1)
                );
            }

            await db.SaveChangesAsync();
        });
        var owner = await client.TokenForAsync(factory, tenant);

        // Isınma.
        await client.TargetYearOkAsync(owner, 2026);
        await client.TargetDetailOkAsync(owner, 2026, TargetScope.Month, 1);

        var stopwatch = Stopwatch.StartNew();
        var year = await client.TargetYearOkAsync(owner, 2026);
        var detail = await client.TargetDetailOkAsync(owner, 2026, TargetScope.Month, 1);
        stopwatch.Stop();

        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(2));
        // 417 satır × ₺1.000,01 = ₺417.004,17 → ₺417.004 (Ocak 2026); Haziran 2025 önceki yılda.
        year.Month(1).Text("actual").ShouldBe("417004");
        year.Month(6).Text("previousYearActual").ShouldBe("417004");
        year.Month(6).Text("actual").ShouldBe("0");
        detail.Text("actual").ShouldBe("417004");
    }

    private static void AllPreviousYearZero(JsonElement year)
    {
        foreach (var month in year.GetProperty("months").EnumerateArray())
        {
            month.Text("previousYearActual").ShouldBe("0");
        }

        foreach (var quarter in year.GetProperty("quarters").EnumerateArray())
        {
            quarter.Text("previousYearActual").ShouldBe("0");
        }
    }
}
