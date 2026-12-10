using System.Net;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;

namespace CompanyScorecard.WebAPI.IntegrationTests.Collections;

/// <summary>
/// Spec 0012 — AC-12 (Req 15, 16): Satış ve Görüntüleyici tahsilat ve önizleme isteğinde 403 alır, hiçbir
/// şey yazılmaz; dört rol de listeyi, özeti ve satırı okur; başka kurumun satırı "bulunamadı" ile aynı
/// yanıttır ve tahsil edilemez; liste ve özet başka kurumun satırını içermez; oturumsuz ve süresi dolmuş
/// oturumla istek reddedilir.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class CollectionAccessTests(ApiFactory factory)
{
    private static readonly DateOnly WonDate = new(2026, 11, 5);

    [Fact]
    public async Task CollectLine_SalesAndViewer_Forbidden()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, _, customer, line, jobId) = await SetupAsync(client, "Yetki Tahsilat");
        var sales = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, "Satış Yetki", UserRole.Sales)
        );
        var viewer = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, "Görüntüleyici Yetki", UserRole.Viewer)
        );
        var before = await factory.CollectionStateAsync(tenant);

        foreach (var session in new[] { sales, viewer })
        {
            using var response = await client.CollectAsync(
                session,
                line.Id(),
                CollectionRequests.CollectBody("100,00", factory.Today(), line.Version())
            );
            await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");

            // Okuma dört role açık.
            (await client.LineOkAsync(session, line.Id())).Text("status").ShouldBe("overdue");
            (await client.ListLinesOkAsync(session)).Total().ShouldBe(3);
            (await client.CollectionSummaryOkAsync(session))
                .GetProperty("overdueCount")
                .GetInt32()
                .ShouldBe(1);
        }

        (await factory.CollectionStateAsync(tenant)).ShouldBe(before);
        await factory.ShouldKeepContractSumAsync(tenant, jobId);
        (await client.LineOkAsync(owner, line.Id())).GetRawText().ShouldBe(line.GetRawText());
    }

    [Fact]
    public async Task CollectPreview_SalesAndViewer_Forbidden()
    {
        using var client = factory.CreateClient();
        var (tenant, _, finance, _, line, _) = await SetupAsync(client, "Yetki Önizleme");
        var sales = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, "Satış Önizleme", UserRole.Sales)
        );
        var viewer = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, "Görüntüleyici Önizleme", UserRole.Viewer)
        );

        foreach (var session in new[] { sales, viewer })
        {
            using var response = await client.PreviewCollectAsync(
                session,
                line.Id(),
                "100,00",
                factory.Today()
            );
            await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
        }

        (await client.PreviewCollectOkAsync(finance, line.Id(), "40,00", factory.Today()))
            .GetProperty("partial")
            .GetBoolean()
            .ShouldBeTrue();
    }

    [Fact]
    public async Task CollectLine_OtherTenant_NotFound()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, _, _, line, jobId) = await SetupAsync(client, "Kiracı Tahsilat");
        var token = CustomerRequests.NewToken();
        var other = await factory.AddTenantAsync($"Başka Kurum Tahsilat {token}", UserRole.Owner);
        var otherFinance = await factory.AddUserAsync(
            other,
            $"Başka Finans {token}",
            UserRole.Finance
        );
        var before = await factory.CollectionStateAsync(tenant);
        var today = factory.Today();

        foreach (var outsider in new[] { other, otherFinance })
        {
            var session = await client.TokenForAsync(factory, outsider);
            var missing = await (
                await client.GetLineAsync(session, Guid.CreateVersion7())
            ).NotFoundBodyAsync();

            (await (await client.GetLineAsync(session, line.Id())).NotFoundBodyAsync()).ShouldBe(
                missing
            );
            (
                await (
                    await client.CollectAsync(
                        session,
                        line.Id(),
                        CollectionRequests.CollectBody("100,00", today, line.Version())
                    )
                ).NotFoundBodyAsync()
            ).ShouldBe(missing);
            (
                await (
                    await client.PreviewCollectAsync(session, line.Id(), "100,00", today)
                ).NotFoundBodyAsync()
            ).ShouldBe(missing);
        }

        (await factory.CollectionStateAsync(tenant)).ShouldBe(before);
        await factory.ShouldKeepContractSumAsync(tenant, jobId);
        (await client.LineOkAsync(owner, line.Id())).GetRawText().ShouldBe(line.GetRawText());
    }

    [Fact]
    public async Task RevenueLines_OtherTenant_Invisible()
    {
        using var client = factory.CreateClient();
        var (_, owner, finance, _, line, _) = await SetupAsync(client, "Kiracı Liste A");
        await client.CollectOkAsync(finance, line.Id(), "100,00", factory.Today());
        var (_, otherOwner, _, _, _, _) = await SetupAsync(client, "Kiracı Liste B");

        foreach (var session in new[] { owner, otherOwner })
        {
            var all = await client.ListLinesOkAsync(session, "all");
            all.Total().ShouldBe(3);
            all.OrganizationTotal().ShouldBe(3);
            var summary = await client.CollectionSummaryOkAsync(session);
            summary.GetProperty("overdueCount").GetInt32().ShouldBe(session == owner ? 0 : 1);
            summary.GetProperty("pendingCount").GetInt32().ShouldBe(2);
        }

        var mine = await client.ListLinesOkAsync(owner, "collected");
        mine.Ids().ShouldBe([line.Id()]);
        (await client.CollectionSummaryOkAsync(owner)).Text("collectedWhole").ShouldBe("100");
        var theirs = await client.ListLinesOkAsync(otherOwner, "all");
        theirs.Ids().ShouldNotContain(line.Id());
        theirs.Statuses().ShouldNotContain("collected");
        (await client.ListLinesOkAsync(otherOwner, "collected")).Total().ShouldBe(0);
        var otherSummary = await client.CollectionSummaryOkAsync(otherOwner);
        otherSummary.Text("collectedWhole").ShouldBe("0");
        otherSummary.GetProperty("collectedCount").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task RevenueLines_Anonymous_Unauthorized()
    {
        using var client = factory.CreateClient();
        var (_, owner, finance, _, line, _) = await SetupAsync(client, "Oturumsuz");
        var today = factory.Today();

        async Task AssertAllRejectedAsync(string? session)
        {
            var requests = new Func<Task<HttpResponseMessage>>[]
            {
                () => client.ListLinesAsync(session),
                () => client.CollectionSummaryAsync(session),
                () => client.GetLineAsync(session, line.Id()),
                () => client.PreviewCollectAsync(session, line.Id(), "100,00", today),
                () =>
                    client.CollectAsync(
                        session,
                        line.Id(),
                        CollectionRequests.CollectBody("100,00", today, line.Version())
                    ),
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
        await AssertAllRejectedAsync(finance);
    }

    /// <summary>
    /// Kendi kurumunda 2026-11-05'te 3 taksitle kazanılmış iş (Kasım GECİKTİ, Aralık ve Ocak BEKLİYOR); ilk
    /// satır (sürümüyle) döner.
    /// </summary>
    private async Task<(
        TestTenant Tenant,
        string Owner,
        string Finance,
        Guid Customer,
        System.Text.Json.JsonElement Line,
        Guid JobId
    )> SetupAsync(HttpClient client, string name)
    {
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(factory, name);
        var (_, job) = await client.WonJobAsync(owner, customer, name, WonDate, "300", 3);
        var line = await client.LineOkAsync(owner, job.JobLines()[0].Id());
        return (tenant, owner, finance, customer, line, job.JobId());
    }
}
