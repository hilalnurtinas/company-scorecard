using System.Net;
using System.Text.Json;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;

namespace CompanyScorecard.WebAPI.IntegrationTests.Jobs;

/// <summary>
/// Spec 0031 — AC-8 (Req 2, 14): Satış ve Görüntüleyici işi tamamlayamaz ve iptal edemez (403, hiçbir şey yazılmaz);
/// başka kurumun işi "bulunamadı" ile aynı yanıttır ve değişmez; oturumsuz, bozuk ya da süresi dolmuş oturumla istek
/// reddedilir.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class JobTransitionAccessTests(ApiFactory factory)
{
    [Fact]
    public async Task JobTransition_SalesAndViewer_Forbidden()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, completable, open) = await SetupAsync(client, "Yetki İş");
        var sales = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, "Satış İş", UserRole.Sales)
        );
        var viewer = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, "Görüntüleyici İş", UserRole.Viewer)
        );
        var before = await factory.JobStateAsync(tenant);

        foreach (var session in new[] { sales, viewer })
        {
            foreach (var job in new[] { completable, open })
            {
                using var complete = await client.CompleteJobAsync(
                    session,
                    job.JobId(),
                    JobRequests.CompleteBody(job.Version())
                );
                await complete.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
                using var cancel = await client.CancelJobAsync(
                    session,
                    job.JobId(),
                    JobRequests.CancelBody("Yetkisiz iptal", job.Version())
                );
                await cancel.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
            }
        }

        (await factory.JobStateAsync(tenant)).ShouldBe(before);
        (await factory.JobEventsAsync(tenant, completable.JobId())).ShouldBeEmpty();
        (await factory.JobEventsAsync(tenant, open.JobId())).ShouldBeEmpty();
        (await client.CompleteJobOkAsync(owner, completable)).Text("status").ShouldBe("completed");
    }

    [Fact]
    public async Task JobTransition_OtherTenant_NotFound()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, completable, open) = await SetupAsync(client, "Kiracı İş");
        var token = CustomerRequests.NewToken();
        var other = await factory.AddTenantAsync($"Başka Kurum İş {token}", UserRole.Owner);
        var otherFinance = await factory.AddUserAsync(
            other,
            $"Başka Finans İş {token}",
            UserRole.Finance
        );
        var before = await factory.JobStateAsync(tenant);
        var otherBefore = await factory.JobStateAsync(other);

        foreach (var outsider in new[] { other, otherFinance })
        {
            var session = await client.TokenForAsync(factory, outsider);
            var missing = await (
                await client.CompleteJobAsync(
                    session,
                    Guid.CreateVersion7(),
                    JobRequests.CompleteBody(1)
                )
            ).NotFoundBodyAsync();
            (
                await (
                    await client.CancelJobAsync(
                        session,
                        Guid.CreateVersion7(),
                        JobRequests.CancelBody("Başka kurum", 1)
                    )
                ).NotFoundBodyAsync()
            ).ShouldBe(missing);

            foreach (var job in new[] { completable, open })
            {
                (
                    await (
                        await client.CompleteJobAsync(
                            session,
                            job.JobId(),
                            JobRequests.CompleteBody(job.Version())
                        )
                    ).NotFoundBodyAsync()
                ).ShouldBe(missing);
                (
                    await (
                        await client.CancelJobAsync(
                            session,
                            job.JobId(),
                            JobRequests.CancelBody("Başka kurum", job.Version())
                        )
                    ).NotFoundBodyAsync()
                ).ShouldBe(missing);
            }
        }

        (await factory.JobStateAsync(tenant)).ShouldBe(before);
        (await factory.JobStateAsync(other)).ShouldBe(otherBefore);
        (await factory.JobEventsAsync(tenant, open.JobId())).ShouldBeEmpty();

        // Kapalı iş de başka kurumdan görünmez: iptal edilmiş işin gerekçesi sızmaz.
        var marker = CustomerRequests.NewToken();
        await client.CancelJobOkAsync(owner, open, $"Kurum içi gerekçe {marker}");
        var outsiderSession = await client.TokenForAsync(factory, other);
        using var again = await client.CancelJobAsync(
            outsiderSession,
            open.JobId(),
            JobRequests.CancelBody("Başka kurum", open.Version())
        );
        again.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await again.Content.ReadAsStringAsync()).ShouldNotContain(marker);
    }

    [Fact]
    public async Task JobTransition_Anonymous_Unauthorized()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, completable, open) = await SetupAsync(client, "Oturumsuz İş");
        var before = await factory.JobStateAsync(tenant);

        async Task AssertRejectedAsync(string? session)
        {
            foreach (var job in new[] { completable, open })
            {
                using var complete = await client.CompleteJobAsync(
                    session,
                    job.JobId(),
                    JobRequests.CompleteBody(job.Version())
                );
                await complete.ShouldBeProblemAsync(
                    HttpStatusCode.Unauthorized,
                    "auth.unauthenticated"
                );
                using var cancel = await client.CancelJobAsync(
                    session,
                    job.JobId(),
                    JobRequests.CancelBody("Oturumsuz", job.Version())
                );
                await cancel.ShouldBeProblemAsync(
                    HttpStatusCode.Unauthorized,
                    "auth.unauthenticated"
                );
            }
        }

        await AssertRejectedAsync(null);
        await AssertRejectedAsync("bozuk-token");

        // Süresi dolmuş oturum (erişim token'ı 15 dk).
        factory.Clock.Advance(TimeSpan.FromMinutes(15));
        await AssertRejectedAsync(owner);

        (await factory.JobStateAsync(tenant)).ShouldBe(before);
    }

    /// <summary>
    /// Kendi kurumunda iki iş: biri tüm satırları tahsil edilmiş (tamamlanabilir), biri açık; Sahip oturumu.
    /// </summary>
    private async Task<(
        TestTenant Tenant,
        string Owner,
        JsonElement Completable,
        JsonElement Open
    )> SetupAsync(HttpClient client, string name)
    {
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(factory, name);
        var (quote, job) = await client.NewJobAsync(owner, customer, $"{name} tamam");
        var completable = await client.CollectAllAsync(factory, finance, quote, job);
        var (_, open) = await client.NewJobAsync(owner, customer, $"{name} açık");
        return (tenant, owner, completable, open);
    }
}
