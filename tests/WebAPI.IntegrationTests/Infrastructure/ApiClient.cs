using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

internal static class ApiClient
{
    public static Task<HttpResponseMessage> LoginAsync(
        this HttpClient client,
        string email,
        string password
    ) => client.PostAsJsonAsync("/api/auth/login", new { email, password });

    public static async Task<string> LoginForTokenAsync(
        this HttpClient client,
        TestTenant tenant,
        string password
    )
    {
        using var response = await client.LoginAsync(tenant.Email, password);
        response.EnsureSuccessStatusCode();
        using var json = await response.ReadJsonAsync();
        return json.RootElement.GetProperty("accessToken").GetString()!;
    }

    public static HttpRequestMessage CurrentOrganizationRequest(string? token, string query = "")
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/organizations/current" + query);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return request;
    }

    public static async Task<JsonDocument> ReadJsonAsync(this HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());
}
