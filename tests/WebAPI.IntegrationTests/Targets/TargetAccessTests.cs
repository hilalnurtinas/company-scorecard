using System.Net;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;

namespace CompanyScorecard.WebAPI.IntegrationTests.Targets;

/// <summary>
/// Spec 0015 — AC-10 (Req 12): Finans, Satış ve Görüntüleyici tabloyu, paneli ve tarihçeyi okur; hedef koyma,
/// değiştirme ve kaldırma istekleri 403 alır, hiçbir şey yazılmaz. Başka kurumun hedefi, tarihçesi ve
/// gerçekleşmesi görünmez ve değiştirilemez. Oturumsuz, bozuk ya da süresi dolmuş oturumla istek reddedilir.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class TargetAccessTests(ApiFactory factory)
{
    private const int Year = 2026;

    [Fact]
    public async Task SetTarget_NonOwner_Forbidden()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, _) = await client.CollectionTenantAsync(
            factory,
            "Hedef Yetki"
        );
        var sales = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, "Satış Hedef", UserRole.Sales)
        );
        var viewer = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, "Görüntüleyici Hedef", UserRole.Viewer)
        );
        await client.SetTargetOkAsync(owner, Year, TargetScope.Month, 12, "450.000");
        await client.SetTargetOkAsync(owner, Year, TargetScope.Quarter, 4, "1.000.000");
        var before = await factory.TargetStateAsync(tenant);
        var sheet = await client.TargetYearOkAsync(owner, Year);
        var monthVersion = sheet.Month(12).Version();
        var quarterVersion = sheet.Quarter(4).Version();

        foreach (var session in new[] { finance, sales, viewer })
        {
            // Okuma dört role açık.
            (await client.TargetYearOkAsync(session, Year))
                .GetRawText()
                .ShouldBe(sheet.GetRawText());
            (await client.TargetDetailOkAsync(session, Year, TargetScope.Month, 12))
                .HistoryRows()
                .ShouldBe([("set", null, "450000", false)]);
            (await client.TargetDetailOkAsync(session, Year, TargetScope.Quarter, 4))
                .Text("target")
                .ShouldBe("1000000");

            var writes = new Func<Task<HttpResponseMessage>>[]
            {
                () =>
                    client.SetTargetAsync(
                        session,
                        Year,
                        TargetScope.Month,
                        12,
                        "400.000",
                        monthVersion
                    ),
                () => client.SetTargetAsync(session, Year, TargetScope.Month, 1, "100.000", null),
                () => client.RemoveTargetAsync(session, Year, TargetScope.Month, 12, monthVersion),
                () =>
                    client.SetTargetAsync(
                        session,
                        Year,
                        TargetScope.Quarter,
                        4,
                        "900.000",
                        quarterVersion
                    ),
                () =>
                    client.RemoveTargetAsync(session, Year, TargetScope.Quarter, 4, quarterVersion),
            };
            foreach (var write in writes)
            {
                using var response = await write();
                await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
            }
        }

        (await factory.TargetStateAsync(tenant)).ShouldBe(before);
        (await client.TargetYearOkAsync(owner, Year)).GetRawText().ShouldBe(sheet.GetRawText());
    }

    [Fact]
    public async Task Targets_OtherTenant_Invisible()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Hedef Kiracı A"
        );
        var (_, job) = await client.WonJobAsync(
            owner,
            customer,
            "Kiracı",
            new DateOnly(2026, 11, 5),
            "3.000",
            3
        );
        await client.CollectOkAsync(finance, job.JobLines()[0].Id(), "1.000,00", factory.Today());
        await client.SetTargetOkAsync(owner, Year, TargetScope.Month, 12, "450.000");
        await client.SetTargetOkAsync(owner, Year, TargetScope.Quarter, 4, "1.000.000");
        var mine = await client.TargetYearOkAsync(owner, Year);
        mine.Month(12).Text("actual").ShouldBe("1000");
        var before = await factory.TargetStateAsync(tenant);
        var monthVersion = mine.Month(12).Version();

        var (other, otherOwner, otherFinance, _) = await client.CollectionTenantAsync(
            factory,
            "Hedef Kiracı B"
        );
        foreach (var session in new[] { otherOwner, otherFinance })
        {
            var theirs = await client.TargetYearOkAsync(session, Year);
            theirs.GetProperty("hasAnyTarget").GetBoolean().ShouldBeFalse();
            theirs.Month(12).Optional("target").ShouldBeNull();
            theirs.Month(12).OptionalVersion().ShouldBeNull();
            theirs.Month(12).Text("actual").ShouldBe("0");
            theirs.Quarter(4).Optional("manualTarget").ShouldBeNull();
            theirs.YearTotal().Optional("target").ShouldBeNull();
            theirs.YearTotal().Text("actual").ShouldBe("0");
            var detail = await client.TargetDetailOkAsync(session, Year, TargetScope.Month, 12);
            detail.Optional("target").ShouldBeNull();
            detail.History().ShouldBeEmpty();
            detail.Text("actual").ShouldBe("0");
        }

        // A'nın sürümüyle değiştirme ya da kaldırma A'nın hedefine ulaşmaz.
        using (
            var remove = await client.RemoveTargetAsync(
                otherOwner,
                Year,
                TargetScope.Month,
                12,
                monthVersion
            )
        )
        {
            await remove.ShouldBeProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        }

        using (
            var change = await client.SetTargetAsync(
                otherOwner,
                Year,
                TargetScope.Month,
                12,
                "1",
                monthVersion
            )
        )
        {
            await change.ShouldBeProblemAsync(
                HttpStatusCode.Conflict,
                "target.concurrency_conflict"
            );
        }

        // B'nin kendi hedefi yalnız B'nindir.
        await client.SetTargetOkAsync(otherOwner, Year, TargetScope.Month, 12, "7.000");
        (await factory.TargetStateAsync(tenant)).ShouldBe(before);
        (await client.TargetYearOkAsync(owner, Year)).GetRawText().ShouldBe(mine.GetRawText());
        (await factory.TargetsAsync(other)).Select(t => t.Amount).ShouldBe([7_000m]);
        (await client.TargetYearOkAsync(otherOwner, Year))
            .YearTotal()
            .Text("target")
            .ShouldBe("7000");
    }

    [Fact]
    public async Task Targets_Anonymous_Unauthorized()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.TargetTenantAsync(factory, "Hedef Oturumsuz");
        var detail = await client.SetTargetOkAsync(owner, Year, TargetScope.Month, 12, "450.000");
        var version = detail.Version();
        var before = await factory.TargetStateAsync(tenant);

        async Task AssertAllRejectedAsync(string? session)
        {
            var requests = new Func<Task<HttpResponseMessage>>[]
            {
                () => client.TargetYearAsync(session),
                () => client.TargetYearAsync(session, Year),
                () => client.TargetDetailAsync(session, Year, TargetScope.Month, 12),
                () => client.TargetDetailAsync(session, Year, TargetScope.Quarter, 4),
                () =>
                    client.SetTargetAsync(session, Year, TargetScope.Month, 12, "400.000", version),
                () => client.SetTargetAsync(session, Year, TargetScope.Quarter, 4, "400.000", null),
                () => client.RemoveTargetAsync(session, Year, TargetScope.Month, 12, version),
                () => client.RemoveTargetAsync(session, Year, TargetScope.Quarter, 4, 1),
            };
            foreach (var request in requests)
            {
                using var response = await request();
                await response.ShouldBeProblemAsync(
                    HttpStatusCode.Unauthorized,
                    "auth.unauthenticated"
                );
            }
        }

        await AssertAllRejectedAsync(null);
        await AssertAllRejectedAsync("bozuk-token");

        // Süresi dolmuş oturum (erişim token'ı 15 dk).
        factory.Clock.Advance(TimeSpan.FromMinutes(15));
        await AssertAllRejectedAsync(owner);
        (await factory.TargetStateAsync(tenant)).ShouldBe(before);
    }
}
