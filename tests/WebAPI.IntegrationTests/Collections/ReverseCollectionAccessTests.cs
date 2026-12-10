using System.Net;
using System.Text.Json;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;

namespace CompanyScorecard.WebAPI.IntegrationTests.Collections;

/// <summary>
/// Spec 0013 — AC-10 (Req 12): Satış ve Görüntüleyici tahsilatı geri alamaz (403, hiçbir şey yazılmaz);
/// başka kurumun satırı "bulunamadı" ile aynı yanıttır ve değişmez; oturumsuz, bozuk ya da süresi dolmuş
/// oturumla istek reddedilir. Her senaryoda Σ satır = sözleşme tutarı.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ReverseCollectionAccessTests(ApiFactory factory)
{
    private static readonly DateOnly WonDate = new(2026, 11, 5);

    [Fact]
    public async Task ReverseCollection_SalesAndViewer_Forbidden()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, _, line, jobId) = await SetupAsync(client, "Yetki Geri Alma");
        var sales = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, "Satış Geri Alma", UserRole.Sales)
        );
        var viewer = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, "Görüntüleyici Geri Alma", UserRole.Viewer)
        );
        var before = await factory.CollectionStateAsync(tenant);

        foreach (var session in new[] { sales, viewer })
        {
            using var response = await client.ReverseAsync(
                session,
                line.Id(),
                CollectionRequests.ReverseBody("Yetkisiz geri alma", line.Version())
            );
            await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");

            // Satırı ve önizlemeyi okurlar (dört rol okur); geri alma düğmesi önyüzde rolle gizlenir.
            (await client.LineOkAsync(session, line.Id())).Text("status").ShouldBe("collected");
        }

        (await factory.CollectionStateAsync(tenant)).ShouldBe(before);
        (await factory.ReversalsAsync(tenant)).ShouldBeEmpty();
        await factory.ShouldKeepContractSumAsync(tenant, jobId);
        (await client.LineOkAsync(owner, line.Id())).GetRawText().ShouldBe(line.GetRawText());
    }

    [Fact]
    public async Task ReverseCollection_OtherTenant_NotFound()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, _, line, jobId) = await SetupAsync(client, "Kiracı Geri Alma");
        var token = CustomerRequests.NewToken();
        var other = await factory.AddTenantAsync($"Başka Kurum Geri Alma {token}", UserRole.Owner);
        var otherFinance = await factory.AddUserAsync(
            other,
            $"Başka Finans Geri Alma {token}",
            UserRole.Finance
        );
        var before = await factory.CollectionStateAsync(tenant);

        foreach (var outsider in new[] { other, otherFinance })
        {
            var session = await client.TokenForAsync(factory, outsider);
            var missing = await (
                await client.ReverseAsync(
                    session,
                    Guid.CreateVersion7(),
                    CollectionRequests.ReverseBody("Başka kurum", line.Version())
                )
            ).NotFoundBodyAsync();

            (
                await (
                    await client.ReverseAsync(
                        session,
                        line.Id(),
                        CollectionRequests.ReverseBody("Başka kurum", line.Version())
                    )
                ).NotFoundBodyAsync()
            ).ShouldBe(missing);
            (await (await client.GetLineAsync(session, line.Id())).NotFoundBodyAsync()).ShouldBe(
                missing
            );
        }

        (await factory.CollectionStateAsync(tenant)).ShouldBe(before);
        (await factory.ReversalsAsync(tenant)).ShouldBeEmpty();
        (await factory.ReversalsAsync(other)).ShouldBeEmpty();
        await factory.ShouldKeepContractSumAsync(tenant, jobId);
        (await client.LineOkAsync(owner, line.Id())).GetRawText().ShouldBe(line.GetRawText());

        // Geri alma kaydı ve gerekçesi de kiracıya aittir: başka kurum geri alınmış satırı da göremez.
        await client.ReverseOkAsync(owner, line.Id(), "Kurum içi gerekçe");
        (await factory.ReversalsAsync(tenant)).Count.ShouldBe(1);
        (await factory.ReversalsAsync(other)).ShouldBeEmpty();
        var outsiderSession = await client.TokenForAsync(factory, other);
        (await client.GetLineAsync(outsiderSession, line.Id())).StatusCode.ShouldBe(
            HttpStatusCode.NotFound
        );
        await factory.ShouldKeepContractSumAsync(tenant, jobId);
    }

    [Fact]
    public async Task ReverseCollection_Anonymous_Unauthorized()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, line, jobId) = await SetupAsync(client, "Oturumsuz Geri Alma");
        var before = await factory.CollectionStateAsync(tenant);

        async Task AssertRejectedAsync(string? session)
        {
            using var response = await client.ReverseAsync(
                session,
                line.Id(),
                CollectionRequests.ReverseBody("Oturumsuz", line.Version())
            );
            await response.ShouldBeProblemAsync(
                HttpStatusCode.Unauthorized,
                "auth.unauthenticated"
            );
        }

        await AssertRejectedAsync(null);
        await AssertRejectedAsync("bozuk-token");

        // Süresi dolmuş oturum (erişim token'ı 15 dk).
        factory.Clock.Advance(TimeSpan.FromMinutes(15));
        await AssertRejectedAsync(owner);
        await AssertRejectedAsync(finance);

        (await factory.CollectionStateAsync(tenant)).ShouldBe(before);
        (await factory.ReversalsAsync(tenant)).ShouldBeEmpty();
        await factory.ShouldKeepContractSumAsync(tenant, jobId);
    }

    /// <summary>
    /// Kendi kurumunda 2026-11-05'te 3 taksitle kazanılmış iş; ilk satır bugün tahsil edilir (Finans) ve
    /// sürümüyle döner.
    /// </summary>
    private async Task<(
        TestTenant Tenant,
        string Owner,
        string Finance,
        JsonElement Line,
        Guid JobId
    )> SetupAsync(HttpClient client, string name)
    {
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(factory, name);
        var (_, job) = await client.WonJobAsync(owner, customer, name, WonDate, "300", 3);
        await client.CollectOkAsync(finance, job.JobLines()[0].Id(), "100,00", factory.Today());
        var line = await client.LineOkAsync(owner, job.JobLines()[0].Id());
        return (tenant, owner, finance, line, job.JobId());
    }
}
