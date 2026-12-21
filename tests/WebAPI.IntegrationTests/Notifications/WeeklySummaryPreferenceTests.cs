using System.Net;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using static CompanyScorecard.WebAPI.IntegrationTests.Notifications.WeeklySummaryRequests;

namespace CompanyScorecard.WebAPI.IntegrationTests.Notifications;

/// <summary>
/// Spec 0038 — AC-10 (Req 10, 13): tercih ucu dört role açıktır; kullanıcı yalnız kendi tercihini görür ve değiştirir
/// (istekteki başka kullanıcı kimliği yok sayılır); tercih kalıcıdır; oturumsuz istek reddedilir. Kullanıcılar uçlarının
/// Sahip dışı reddi spec 0024 testlerindedir (<c>UserAccessTests</c>) ve değişmez.
/// </summary>
[Collection(WeeklySummaryCollection.Name)]
[Trait("Category", "Integration")]
public sealed class WeeklySummaryPreferenceTests(WeeklySummaryFixture fixture)
{
    private ApiFactory Factory => fixture.Factory;

    [Fact]
    public async Task WeeklySummaryPreference_Endpoints_OwnUserOnly()
    {
        using var client = Factory.CreateClient();
        var owner = await Factory.AddTenantAsync(
            $"Tercih {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        var finance = await Factory.AddUserAsync(owner, "Tercih Finans", UserRole.Finance);
        var sales = await Factory.AddUserAsync(owner, "Tercih Satış", UserRole.Sales);
        var viewer = await Factory.AddUserAsync(owner, "Tercih İzleyici", UserRole.Viewer);
        var ownerToken = await client.TokenForAsync(Factory, owner);
        var financeToken = await client.TokenForAsync(Factory, finance);

        // Rol varsayılanı ve kendi adresi.
        (await client.PreferenceOkAsync(ownerToken)).ShouldBe((true, owner.Email));
        (await client.PreferenceOkAsync(financeToken)).ShouldBe((false, finance.Email));
        (await client.PreferenceOkAsync(await client.TokenForAsync(Factory, sales))).ShouldBe(
            (false, sales.Email)
        );

        // Dört rol kendi tercihini değiştirir (Görüntüleyici dahil) ve kalıcıdır.
        var viewerToken = await client.TokenForAsync(Factory, viewer);
        (await client.SetPreferenceOkAsync(viewerToken, true)).ShouldBe((true, viewer.Email));
        (await client.PreferenceOkAsync(viewerToken)).ShouldBe((true, viewer.Email));
        (await client.SetPreferenceOkAsync(financeToken, true)).ShouldBe((true, finance.Email));
        (await client.PreferenceOkAsync(financeToken)).ShouldBe((true, finance.Email));

        // Başka kullanıcının kimliği gövdede olsa da yalnız oturumdaki kullanıcı değişir.
        using (
            var response = await client.SetPreferenceAsync(
                financeToken,
                new
                {
                    enabled = false,
                    userId = owner.UserId,
                    organizationId = owner.OrganizationId,
                }
            )
        )
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        (await client.PreferenceOkAsync(financeToken)).ShouldBe((false, finance.Email));
        (await client.PreferenceOkAsync(ownerToken)).ShouldBe((true, owner.Email));

        // Sahip kendi tercihini kapatır; diğerlerinin tercihi değişmez.
        (await client.SetPreferenceOkAsync(ownerToken, false)).ShouldBe((false, owner.Email));
        (await client.PreferenceOkAsync(viewerToken)).ShouldBe((true, viewer.Email));
        var rows = await Factory.PreferencesAsync(owner);
        rows.Single(p => p.UserId == owner.UserId).Enabled.ShouldBeFalse();
        rows.Single(p => p.UserId == finance.UserId).Enabled.ShouldBeFalse();
        rows.Single(p => p.UserId == viewer.UserId).Enabled.ShouldBeTrue();
        rows.ShouldNotContain(p => p.UserId == sales.UserId);

        // Başka kurumun kullanıcısı bu kurumun tercihlerini görmez ve değiştirmez.
        var other = await Factory.AddTenantAsync(
            $"Tercih B {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        var otherToken = await client.TokenForAsync(Factory, other);
        (await client.SetPreferenceOkAsync(otherToken, false)).ShouldBe((false, other.Email));
        (await Factory.PreferencesAsync(owner)).Count.ShouldBe(3);

        // Tercih seçilmemiş gövde reddedilir.
        using var invalid = await client.SetPreferenceAsync(ownerToken, new { });
        invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task WeeklySummaryPreference_Endpoints_Anonymous_Unauthorized()
    {
        using var client = Factory.CreateClient();

        using var get = await client.GetPreferenceAsync(null);
        using var put = await client.SetPreferenceAsync(null, new { enabled = false });
        using var forged = await client.GetPreferenceAsync("forged.token.value");

        get.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        put.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        forged.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
