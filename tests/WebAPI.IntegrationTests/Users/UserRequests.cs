using System.Net;
using System.Text.Json;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Users;

internal static class UserRequests
{
    public static string RoleName(UserRole role) => role.ToName();

    public static Task<HttpResponseMessage> ListUsersAsync(this HttpClient client, string? token) =>
        client.SendAsync(HttpMethod.Get, "/api/users", token);

    public static async Task<JsonElement[]> ListUsersOkAsync(this HttpClient client, string token)
    {
        using var response = await client.ListUsersAsync(token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return [.. (await response.ReadElementAsync()).GetProperty("users").EnumerateArray()];
    }

    public static async Task<JsonElement> RowAsync(this HttpClient client, string token, Guid id) =>
        (await client.ListUsersOkAsync(token)).Single(u => u.GetProperty("id").GetGuid() == id);

    public static uint Ver(this JsonElement row) => row.GetProperty("version").GetUInt32();

    public static Task<HttpResponseMessage> InviteAsync(
        this HttpClient client,
        string? token,
        string? fullName,
        string? email,
        UserRole role = UserRole.Sales
    ) =>
        client.SendAsync(
            HttpMethod.Post,
            "/api/user-invitations",
            token,
            new
            {
                fullName,
                email,
                role = role.ToName(),
            }
        );

    public static async Task<(Guid Id, string Token)> InviteOkAsync(
        this HttpClient client,
        string token,
        string fullName,
        string email,
        UserRole role = UserRole.Sales
    )
    {
        using var response = await client.InviteAsync(token, fullName, email, role);
        response.StatusCode.ShouldBe(
            HttpStatusCode.Created,
            await response.Content.ReadAsStringAsync()
        );
        var body = await response.ReadElementAsync();
        return (body.GetProperty("invitationId").GetGuid(), body.GetProperty("token").GetString()!);
    }

    public static Task<HttpResponseMessage> RenewAsync(
        this HttpClient client,
        string? token,
        Guid id,
        uint version
    ) =>
        client.SendAsync(
            HttpMethod.Post,
            $"/api/user-invitations/{id}/renew",
            token,
            new { version }
        );

    public static Task<HttpResponseMessage> RevokeAsync(
        this HttpClient client,
        string? token,
        Guid id,
        uint version
    ) =>
        client.SendAsync(
            HttpMethod.Post,
            $"/api/user-invitations/{id}/revoke",
            token,
            new { version }
        );

    public static Task<HttpResponseMessage> ChangeRoleAsync(
        this HttpClient client,
        string? token,
        Guid id,
        UserRole role,
        uint version
    ) =>
        client.SendAsync(
            HttpMethod.Put,
            $"/api/users/{id}/role",
            token,
            new { role = role.ToName(), version }
        );

    public static Task<HttpResponseMessage> DeactivateAsync(
        this HttpClient client,
        string? token,
        Guid id,
        uint version
    ) => client.SendAsync(HttpMethod.Post, $"/api/users/{id}/deactivate", token, new { version });

    public static Task<HttpResponseMessage> ReactivateAsync(
        this HttpClient client,
        string? token,
        Guid id,
        uint version
    ) => client.SendAsync(HttpMethod.Post, $"/api/users/{id}/reactivate", token, new { version });

    public static async Task ShouldBeNoContentAsync(this HttpResponseMessage response) =>
        response.StatusCode.ShouldBe(
            HttpStatusCode.NoContent,
            await response.Content.ReadAsStringAsync()
        );

    public static Task<HttpResponseMessage> CurrentAsync(this HttpClient client, string token) =>
        client.SendAsync(HttpMethod.Get, "/api/organizations/current", token);
}
