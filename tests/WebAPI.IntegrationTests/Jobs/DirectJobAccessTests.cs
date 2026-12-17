using System.Net;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;

namespace CompanyScorecard.WebAPI.IntegrationTests.Jobs;

/// <summary>
/// Spec 0036 — AC-9 (Req 12; plan R7): Görüntüleyici teklifsiz iş açamaz ve önizleyemez (403, hiçbir şey yazılmaz);
/// başka kurumun müşterisiyle istek "bulunamadı" (rastgele kimlikle aynı yanıt) ve iki kurumda da hiçbir şey yazılmaz;
/// oturumsuz ya da bozuk oturumla istek reddedilir; A kurumunun teklifsiz işi B'nin listesinde, aramasında ve satır
/// panelinde görünmez.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class DirectJobAccessTests(ApiFactory factory)
{
    [Fact]
    public async Task DirectJob_Viewer_Forbidden()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, customer) = await SetupAsync(client, "Görüntüleyici");
        var viewer = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, "Görüntüleyici Doğrudan", UserRole.Viewer)
        );
        var body = JobRequests.DirectJobBody(customer, "Yetkisiz", factory.Today(), "1.000,00");
        var before = await factory.TenantStateAsync(tenant);

        using (var create = await client.CreateDirectJobAsync(viewer, body))
        {
            await create.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
        }

        using (
            var preview = await client.PreviewDirectJobAsync(
                viewer,
                JobRequests.DirectPreviewBodyOf(body)
            )
        )
        {
            await preview.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
        }

        (await factory.TenantStateAsync(tenant)).ShouldBe(before);
        (await client.CreateDirectJobOkAsync(owner, body)).Text("number").ShouldBe("İŞ-001");
    }

    [Fact]
    public async Task DirectJob_OtherTenantCustomer_NotFound()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, _) = await SetupAsync(client, "Kiracı A");
        var (other, otherOwner, otherCustomer) = await SetupAsync(client, "Kiracı B");
        var today = factory.Today();
        var before = await factory.TenantStateAsync(tenant);
        var otherBefore = await factory.TenantStateAsync(other);

        var foreign = await (
            await client.CreateDirectJobAsync(
                owner,
                JobRequests.DirectJobBody(otherCustomer, "Başka kurum", today, "1.000,00")
            )
        ).NotFoundBodyAsync();
        var missing = await (
            await client.CreateDirectJobAsync(
                owner,
                JobRequests.DirectJobBody(Guid.CreateVersion7(), "Yok", today, "1.000,00")
            )
        ).NotFoundBodyAsync();
        foreign.ShouldBe(missing);

        (await factory.TenantStateAsync(tenant)).ShouldBe(before);
        (await factory.TenantStateAsync(other)).ShouldBe(otherBefore);

        // B kendi müşterisiyle açabilir: kurum yalnız oturumdan.
        (
            await client.CreateDirectJobOkAsync(
                otherOwner,
                JobRequests.DirectJobBody(otherCustomer, "Kendi", today, "1.000,00")
            )
        )
            .Text("number")
            .ShouldBe("İŞ-001");
        (await factory.TenantStateAsync(tenant)).ShouldBe(before);
    }

    [Fact]
    public async Task DirectJob_Anonymous_Unauthorized()
    {
        using var client = factory.CreateClient();
        var (tenant, _, customer) = await SetupAsync(client, "Oturumsuz");
        var body = JobRequests.DirectJobBody(customer, "Oturumsuz", factory.Today(), "1.000,00");
        var before = await factory.TenantStateAsync(tenant);

        foreach (var session in new[] { null, "bozuk-token" })
        {
            using var create = await client.CreateDirectJobAsync(session, body);
            await create.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
            using var preview = await client.PreviewDirectJobAsync(
                session,
                JobRequests.DirectPreviewBodyOf(body)
            );
            await preview.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
        }

        (await factory.TenantStateAsync(tenant)).ShouldBe(before);
    }

    [Fact]
    public async Task DirectJob_OtherTenant_NotListed()
    {
        using var client = factory.CreateClient();
        var (_, owner, customer) = await SetupAsync(client, "Liste A");
        var (_, otherOwner, _) = await SetupAsync(client, "Liste B");
        var created = await client.CreateDirectJobOkAsync(
            owner,
            JobRequests.DirectJobBody(customer, "Görünmez", factory.Today(), "1.000,00")
        );
        var lineId = created.GetProperty("firstLineId").GetGuid();

        (await client.ListLinesOkAsync(owner, "all"))
            .Items()
            .Select(i => i.Id())
            .ShouldBe([lineId]);
        (await client.ListLinesOkAsync(otherOwner, "all")).Items().ShouldBeEmpty();
        (await client.ListLinesOkAsync(otherOwner, "all", created.Text("number")))
            .Items()
            .ShouldBeEmpty();

        var foreign = await (await client.GetLineAsync(otherOwner, lineId)).NotFoundBodyAsync();
        var missing = await (
            await client.GetLineAsync(otherOwner, Guid.CreateVersion7())
        ).NotFoundBodyAsync();
        foreign.ShouldBe(missing);
    }

    private async Task<(TestTenant Tenant, string Owner, Guid Customer)> SetupAsync(
        HttpClient client,
        string name
    )
    {
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync(
            $"Doğrudan Erişim {name} {token}",
            UserRole.Owner
        );
        var owner = await client.TokenForAsync(factory, tenant);
        return (
            tenant,
            owner,
            await client.CreateCustomerIdAsync(owner, $"Müşteri {name} {token}")
        );
    }
}
