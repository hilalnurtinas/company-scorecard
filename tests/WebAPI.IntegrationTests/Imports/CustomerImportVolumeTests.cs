using System.Diagnostics;
using System.Net;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.TestSupport.Import;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Imports;

/// <summary>Spec 0021 — AC-9: 10.000 satırlık geçerli dosyanın önizlemesi ve aktarımı ayrı ayrı &lt; 10 sn.</summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class CustomerImportVolumeTests(ApiFactory factory)
{
    [Fact]
    public async Task TenThousandRows_Under10s()
    {
        using var client = factory.CreateClient();
        var tenant = await factory.AddTenantAsync(
            $"Aktarım Hacim {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        var owner = await client.TokenForAsync(factory, tenant);
        var file = XlsxBuilder.Build([
            ImportRequests.Headers,
            .. Enumerable
                .Range(1, 10_000)
                .Select(i =>
                    (IReadOnlyList<object?>)
                        [
                            $"Hacim Müşterisi {i:D5}",
                            $"Yetkili {i}",
                            $"m{i}@hacim.example",
                            $"0532 {i:D7}",
                            "hacim, test",
                        ]
                ),
        ]);

        var preview = Stopwatch.StartNew();
        var result = await client.PreviewOkAsync(owner, file);
        preview.Stop();
        result.GetProperty("customerCount").GetInt32().ShouldBe(10_000);
        preview.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10));

        var import = Stopwatch.StartNew();
        using var response = await client.ImportAsync(owner, file);
        import.Stop();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        import.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10));
        (await factory.CustomerCountAsync(tenant)).ShouldBe(10_000);
    }
}
