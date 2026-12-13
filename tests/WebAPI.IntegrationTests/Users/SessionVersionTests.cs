using System.Net;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Users;

/// <summary>
/// Spec 0024 Req 8 (oturum sürümü) ve Req 7 / BR (erişimi kapalı kullanıcı girişte yanlış parolayla aynı iletiyi alır).
/// Sürüm doğrudan veritabanında değiştirilir; kullanıcı yönetimi uçlarıyla uçtan uca akış UserManagementTests'te.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class SessionVersionTests(ApiFactory factory)
{
    private async Task<(TestTenant User, string Token, HttpClient Client)> SignedInAsync(
        string name
    )
    {
        var client = factory.CreateClient();
        var owner = await factory.AddTenantAsync(
            $"Oturum {name} {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        var user = await factory.AddUserAsync(owner, $"Oturum {name}", UserRole.Sales);
        return (user, await client.TokenForAsync(factory, user), client);
    }

    private async Task<HttpResponseMessage> CurrentAsync(HttpClient client, string token)
    {
        using var request = ApiClient.CurrentOrganizationRequest(token);
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task SessionVersionChanged_OldTokenExpired_NewLoginWorks()
    {
        var (user, token, client) = await SignedInAsync("Sürüm");
        using (var before = await CurrentAsync(client, token))
        {
            before.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        await factory.WithTenantDbAsync(user, async db =>
            await db
                .Users.Where(u => u.Id == user.UserId)
                .ExecuteUpdateAsync(s =>
                    s.SetProperty(u => u.SessionVersion, u => u.SessionVersion + 1)
                )
        );

        using (var after = await CurrentAsync(client, token))
        {
            var problem = await CustomerRequests.ShouldBeProblemAsync(
                after,
                HttpStatusCode.Unauthorized,
                "auth.session_expired"
            );
            problem
                .GetProperty("title")
                .GetString()
                .ShouldBe("Oturumunuz sona erdi. Yeniden giriş yapın.");
        }

        var fresh = await client.TokenForAsync(factory, user);
        using var again = await CurrentAsync(client, fresh);
        again.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Deactivated_OldTokenExpired_LoginSameMessageAsWrongPassword()
    {
        var (user, token, client) = await SignedInAsync("Kapalı");
        await factory.WithTenantDbAsync(user, async db =>
            await db
                .Users.Where(u => u.Id == user.UserId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false))
        );

        using (var old = await CurrentAsync(client, token))
        {
            await CustomerRequests.ShouldBeProblemAsync(
                old,
                HttpStatusCode.Unauthorized,
                "auth.session_expired"
            );
        }

        using var login = await client.LoginAsync(user.Email, factory.Password);
        using var wrong = await client.LoginAsync(user.Email, factory.Password + "x");
        login.StatusCode.ShouldBe(wrong.StatusCode);
        var a = await CustomerRequests.ShouldBeProblemAsync(
            login,
            HttpStatusCode.Unauthorized,
            "auth.invalid_credentials"
        );
        var b = await CustomerRequests.ShouldBeProblemAsync(
            wrong,
            HttpStatusCode.Unauthorized,
            "auth.invalid_credentials"
        );
        a.GetProperty("title").GetString().ShouldBe(b.GetProperty("title").GetString());
    }

    [Fact]
    public async Task AnonymousEndpoint_StaleTokenDoesNotBlock()
    {
        var (user, token, client) = await SignedInAsync("Anonim");
        await factory.WithTenantDbAsync(user, async db =>
            await db
                .Users.Where(u => u.Id == user.UserId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.SessionVersion, 9))
        );

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = System.Net.Http.Json.JsonContent.Create(
                new { email = user.Email, password = factory.Password }
            ),
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Bearer",
            token
        );
        using var response = await client.SendAsync(request);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }
}
