using System.Net;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;

namespace CompanyScorecard.WebAPI.IntegrationTests.Jobs;

/// <summary>
/// Spec 0037 — AC-9 (Req 8, 9; plan R1): iş panelini dört rol de okur (aynı yanıt); başka kurumun iş kimliği ile var
/// olmayan kimlik bayt bayt aynı "bulunamadı" yanıtını alır ve A'nın işi B'nin hiçbir iş paneli yanıtında görünmez;
/// oturumsuz, bozuk ya da süresi dolmuş oturumla okuma reddedilir. Okuma hiçbir şey yazmaz.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class JobDetailAccessTests(ApiFactory factory)
{
    [Fact]
    public async Task JobDetail_AllRoles_Ok()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, quoteJob, directJob) = await SetupAsync(client, "Roller");
        var sales = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, "Satış Panel", UserRole.Sales)
        );
        var viewer = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, "Görüntüleyici Panel", UserRole.Viewer)
        );
        var before = await factory.JobStateAsync(tenant);

        foreach (var jobId in new[] { quoteJob, directJob })
        {
            var expected = (await client.JobDetailOkAsync(owner, jobId)).GetRawText();
            foreach (var session in new[] { sales, finance, viewer })
            {
                (await client.JobDetailOkAsync(session, jobId)).GetRawText().ShouldBe(expected);
            }
        }

        // Satır panelindeki iş bağlantısı (jobId) da dört role görünür.
        var lineId = (await client.JobDetailOkAsync(owner, directJob)).JobLines()[0].Id();
        foreach (var session in new[] { owner, sales, finance, viewer })
        {
            (await client.LineOkAsync(session, lineId))
                .GetProperty("jobId")
                .GetGuid()
                .ShouldBe(directJob);
        }

        // Panelin açılması olay kaydına yazılmaz; hiçbir şey değişmez.
        (await factory.JobStateAsync(tenant)).ShouldBe(before);
    }

    [Fact]
    public async Task JobDetail_OtherTenant_IndistinguishableFromMissing()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, _, quoteJob, directJob) = await SetupAsync(client, "Kiracı A");
        var marker = CustomerRequests.NewToken();
        var aDirect = await client.JobDetailOkAsync(owner, directJob);
        await client.CancelJobOkAsync(owner, aDirect, $"Kurum içi gerekçe {marker}");
        var aQuote = await client.JobDetailOkAsync(owner, quoteJob);
        var aCustomerTitle = aQuote.Text("customerTitle");
        var aQuoteNumberOwner = aQuote.Text("quoteNumber");

        var (other, otherOwner, otherFinance, otherQuoteJob, otherDirectJob) = await SetupAsync(
            client,
            "Kiracı B"
        );
        var before = await factory.JobStateAsync(tenant);
        var otherBefore = await factory.JobStateAsync(other);

        foreach (var session in new[] { otherOwner, otherFinance })
        {
            var missing = await (
                await client.GetJobDetailAsync(session, Guid.CreateVersion7())
            ).NotFoundBodyAsync();
            foreach (var jobId in new[] { quoteJob, directJob })
            {
                var body = await (
                    await client.GetJobDetailAsync(session, jobId)
                ).NotFoundBodyAsync();
                body.ShouldBe(missing);
                body.ShouldNotContain(marker);
                body.ShouldNotContain(aCustomerTitle);
            }

            // B'nin kendi iş panelleri A'nın hiçbir verisini taşımaz.
            foreach (var jobId in new[] { otherQuoteJob, otherDirectJob })
            {
                var raw = (await client.JobDetailOkAsync(session, jobId)).GetRawText();
                raw.ShouldNotContain(quoteJob.ToString());
                raw.ShouldNotContain(directJob.ToString());
                raw.ShouldNotContain(aCustomerTitle);
                raw.ShouldNotContain(marker);
            }
        }

        // A kendi işini görür; B'nin okumaları hiçbir şey yazmadı.
        (await client.JobDetailOkAsync(owner, quoteJob))
            .Text("quoteNumber")
            .ShouldBe(aQuoteNumberOwner);
        (await factory.JobStateAsync(tenant)).ShouldBe(before);
        (await factory.JobStateAsync(other)).ShouldBe(otherBefore);
    }

    [Fact]
    public async Task JobDetail_Anonymous_Unauthorized()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, _, quoteJob, directJob) = await SetupAsync(client, "Oturumsuz Panel");
        var before = await factory.JobStateAsync(tenant);

        async Task AssertRejectedAsync(string? session)
        {
            foreach (var jobId in new[] { quoteJob, directJob, Guid.CreateVersion7() })
            {
                using var response = await client.GetJobDetailAsync(session, jobId);
                await response.ShouldBeProblemAsync(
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

    /// <summary>Kendi kurumunda tekliften açılmış ve teklifsiz birer iş; Sahip ve Finans oturumu.</summary>
    private async Task<(
        TestTenant Tenant,
        string Owner,
        string Finance,
        Guid QuoteJob,
        Guid DirectJob
    )> SetupAsync(HttpClient client, string name)
    {
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            $"İş Paneli {name}"
        );
        var (_, quoteJob) = await client.NewJobAsync(owner, customer, $"{name} teklifli");
        var direct = await client.CreateDirectJobOkAsync(
            finance,
            JobRequests.DirectJobBody(
                customer,
                $"{name} teklifsiz",
                factory.Today(),
                "2.000,00",
                QuoteWinRequests.Equal,
                2
            )
        );
        return (tenant, owner, finance, quoteJob.JobId(), direct.JobId());
    }
}
