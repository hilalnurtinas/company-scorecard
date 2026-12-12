using System.Net;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.TestSupport.Import;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Imports;

/// <summary>
/// Spec 0021 — AC-8: Finans ve Görüntüleyici 403, oturumsuz 401; aktarım yalnız kendi kurumuna yazar; yetkili
/// kişi, e-posta, telefon ve dosya adı loglarda, olay kaydında ve hata iletilerinde geçmez (KVKK, Req 11).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class CustomerImportAccessTests(ApiFactory factory)
{
    private static byte[] ValidFile(string title) =>
        XlsxBuilder.Build([ImportRequests.Headers, [title, null, null, null, null]]);

    [Fact]
    public async Task FinanceViewerAnonymous_Rejected_NothingWritten()
    {
        using var client = factory.CreateClient();
        var owner = await factory.AddTenantAsync(
            $"Aktarım Yetki {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        var file = ValidFile("Yetkisiz Kart");
        foreach (var role in new[] { UserRole.Finance, UserRole.Viewer })
        {
            var user = await factory.AddUserAsync(owner, $"Aktarım {role}", role);
            var token = await client.TokenForAsync(factory, user);
            using (var template = await client.TemplateAsync(token))
            {
                await template.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
            }

            using (var preview = await client.PreviewAsync(token, file))
            {
                await preview.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
            }

            using var import = await client.ImportAsync(token, file);
            await import.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
        }

        using (var anonymous = await client.ImportAsync(null, file))
        {
            anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using (var anonymousTemplate = await client.TemplateAsync(null))
        {
            anonymousTemplate.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await factory.CustomerCountAsync(owner)).ShouldBe(0);
    }

    [Fact]
    public async Task SalesImport_OwnTenantOnly_PersonalDataNotLogged()
    {
        using var client = factory.CreateClient();
        var marker = CustomerRequests.NewToken();
        var owner = await factory.AddTenantAsync($"Aktarım KVKK {marker}", UserRole.Owner);
        var sales = await factory.AddUserAsync(owner, "Aktarım Satış", UserRole.Sales);
        var other = await factory.AddTenantAsync($"Aktarım Diğer {marker}", UserRole.Owner);
        var salesToken = await client.TokenForAsync(factory, sales);

        // Hatalı e-posta ve telefon değerleri hata iletisinde tekrar edilmez.
        var bad = XlsxBuilder.Build([
            ImportRequests.Headers,
            [$"Kişisel {marker}", $"Yetkili{marker}", $"bozuk{marker}", $"tel{marker}", null],
        ]);
        var preview = await client.PreviewOkAsync(salesToken, bad);
        preview.Errors().ShouldAllBe(e => !e.Contains(marker));

        var good = XlsxBuilder.Build([
            ImportRequests.Headers,
            [
                $"Kişisel {marker}",
                $"Yetkili {marker}",
                $"k{marker}@ornek.example",
                "0532 111 22 33",
                null,
            ],
        ]);
        using var response = await client.ImportAsync(salesToken, good, $"gizli-{marker}.xlsx");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());

        (await factory.CustomerCountAsync(owner)).ShouldBe(1);
        (await factory.CustomerCountAsync(other)).ShouldBe(0);
        var events = await factory.ImportEventsAsync(owner);
        events.ShouldHaveSingleItem().UserId.ShouldBe(sales.UserId);
        (await factory.ImportEventsAsync(other)).ShouldBeEmpty();
        factory.CapturedLogs.ShouldAllBe(line =>
            !line.Contains($"Yetkili {marker}")
            && !line.Contains($"k{marker}@ornek.example")
            && !line.Contains($"gizli-{marker}")
            && !line.Contains($"bozuk{marker}")
        );
    }
}
