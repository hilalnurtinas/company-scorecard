using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Customers;

/// <summary>Müşteri uçları için istek yardımcıları. Koleksiyon tek veritabanını paylaşır: her test kendi
/// benzersiz belirtecini (<see cref="NewToken"/>) unvan/etiketlerde kullanır.</summary>
internal static class CustomerRequests
{
    public const string BasePath = "/api/customers";

    /// <summary>Teste özgü belirteç (yalnız a-f ve rakam: Türkçe harf dönüşümünden etkilenmez).</summary>
    public static string NewToken() => Guid.NewGuid().ToString("N")[..10];

    public static async Task<string> TokenForAsync(
        this HttpClient client,
        ApiFactory factory,
        TestTenant user
    ) => await client.LoginForTokenAsync(user, factory.Password);

    public static async Task<HttpResponseMessage> SendAsync(
        this HttpClient client,
        HttpMethod method,
        string url,
        string? token,
        object? body = null
    )
    {
        using var request = new HttpRequestMessage(method, url);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await client.SendAsync(request);
    }

    public static Task<HttpResponseMessage> CreateCustomerAsync(
        this HttpClient client,
        string? token,
        object body
    ) => client.SendAsync(HttpMethod.Post, BasePath, token, body);

    public static Task<HttpResponseMessage> UpdateCustomerAsync(
        this HttpClient client,
        string? token,
        Guid id,
        object body
    ) => client.SendAsync(HttpMethod.Put, $"{BasePath}/{id}", token, body);

    public static Task<HttpResponseMessage> GetCustomerAsync(
        this HttpClient client,
        string? token,
        Guid id
    ) => client.SendAsync(HttpMethod.Get, $"{BasePath}/{id}", token);

    public static Task<HttpResponseMessage> ListCustomersAsync(
        this HttpClient client,
        string? token,
        string? search = null,
        int? page = null
    )
    {
        var query = new List<string>();
        if (search is not null)
        {
            query.Add("search=" + Uri.EscapeDataString(search));
        }

        if (page is not null)
        {
            query.Add($"page={page}");
        }

        var url = query.Count == 0 ? BasePath : BasePath + "?" + string.Join('&', query);
        return client.SendAsync(HttpMethod.Get, url, token);
    }

    /// <summary>Oluşturur, 201 bekler ve kartı döndürür.</summary>
    public static async Task<JsonElement> CreateCustomerOkAsync(
        this HttpClient client,
        string token,
        object body
    )
    {
        using var response = await client.CreateCustomerAsync(token, body);
        response.StatusCode.ShouldBe(
            HttpStatusCode.Created,
            await response.Content.ReadAsStringAsync()
        );
        return await response.ReadElementAsync();
    }

    /// <summary>Kartı okur (200 bekler).</summary>
    public static async Task<JsonElement> GetCustomerOkAsync(
        this HttpClient client,
        string token,
        Guid id
    )
    {
        using var response = await client.GetCustomerAsync(token, id);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.ReadElementAsync();
    }

    /// <summary>Listeyi okur (200 bekler).</summary>
    public static async Task<JsonElement> ListCustomersOkAsync(
        this HttpClient client,
        string token,
        string? search = null,
        int? page = null
    )
    {
        using var response = await client.ListCustomersAsync(token, search, page);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.ReadElementAsync();
    }

    public static async Task<JsonElement> ReadElementAsync(this HttpResponseMessage response)
    {
        using var json = await response.ReadJsonAsync();
        return json.RootElement.Clone();
    }

    public static Guid Id(this JsonElement customer) => customer.GetProperty("id").GetGuid();

    public static uint Version(this JsonElement customer) =>
        customer.GetProperty("version").GetUInt32();

    public static string? OptionalString(this JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
            ? value.GetString()
            : null;

    public static string[] Tags(this JsonElement customer) =>
        [.. customer.GetProperty("tags").EnumerateArray().Select(t => t.GetString()!)];

    public static string[] Titles(this JsonElement page) =>
        [
            .. page.GetProperty("items")
                .EnumerateArray()
                .Select(c => c.GetProperty("title").GetString()!),
        ];

    public static int Total(this JsonElement page) => page.GetProperty("total").GetInt32();

    /// <summary>Hata yanıtı: durum, problem içerik tipi ve kod.</summary>
    public static async Task<JsonElement> ShouldBeProblemAsync(
        this HttpResponseMessage response,
        HttpStatusCode status,
        string code
    )
    {
        response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync());
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        var problem = await response.ReadElementAsync();
        problem.GetProperty("code").GetString().ShouldBe(code);
        problem.GetProperty("status").GetInt32().ShouldBe((int)status);
        return problem;
    }
}
