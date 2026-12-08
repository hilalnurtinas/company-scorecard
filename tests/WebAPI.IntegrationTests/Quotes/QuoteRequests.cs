using System.Globalization;
using System.Net;
using System.Text.Json;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Teklif uçları için istek yardımcıları (spec 0006). Koleksiyon tek veritabanını paylaşır: her test
/// kendi belirtecini (<see cref="CustomerRequests.NewToken"/>) konu ve müşteri unvanında kullanır; kurum
/// genelindeki sayaca bakan testler kendi kurumlarını açar (<see cref="ApiFactory.AddTenantAsync"/>).
/// Gövdeler sözlüktür: alan adları sözleşmedeki gibi camelCase yazılır.
/// </summary>
internal static class QuoteRequests
{
    public const string BasePath = "/api/quotes";
    public const string AssigneesPath = "/api/organizations/current/assignees";

    public static Task<HttpResponseMessage> CreateQuoteAsync(
        this HttpClient client,
        string? token,
        object body
    ) => client.SendAsync(HttpMethod.Post, BasePath, token, body);

    public static Task<HttpResponseMessage> UpdateQuoteAsync(
        this HttpClient client,
        string? token,
        Guid id,
        object body
    ) => client.SendAsync(HttpMethod.Put, $"{BasePath}/{id}", token, body);

    public static Task<HttpResponseMessage> GetQuoteAsync(
        this HttpClient client,
        string? token,
        Guid id
    ) => client.SendAsync(HttpMethod.Get, $"{BasePath}/{id}", token);

    public static Task<HttpResponseMessage> ListAssigneesAsync(
        this HttpClient client,
        string? token
    ) => client.SendAsync(HttpMethod.Get, AssigneesPath, token);

    public static Task<HttpResponseMessage> ListQuotesAsync(
        this HttpClient client,
        string? token,
        string? search = null,
        Guid? customerId = null,
        int? page = null
    )
    {
        var query = new List<string>();
        if (search is not null)
        {
            query.Add("search=" + Uri.EscapeDataString(search));
        }

        if (customerId is not null)
        {
            query.Add($"customerId={customerId}");
        }

        if (page is not null)
        {
            query.Add($"page={page}");
        }

        var url = query.Count == 0 ? BasePath : BasePath + "?" + string.Join('&', query);
        return client.SendAsync(HttpMethod.Get, url, token);
    }

    /// <summary>Oluşturur, 201 bekler ve teklifi döndürür.</summary>
    public static async Task<JsonElement> CreateQuoteOkAsync(
        this HttpClient client,
        string token,
        object body
    )
    {
        using var response = await client.CreateQuoteAsync(token, body);
        response.StatusCode.ShouldBe(
            HttpStatusCode.Created,
            await response.Content.ReadAsStringAsync()
        );
        return await response.ReadElementAsync();
    }

    /// <summary>Düzenler, 200 bekler ve teklifi döndürür.</summary>
    public static async Task<JsonElement> UpdateQuoteOkAsync(
        this HttpClient client,
        string token,
        Guid id,
        object body
    )
    {
        using var response = await client.UpdateQuoteAsync(token, id, body);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    public static async Task<JsonElement> GetQuoteOkAsync(
        this HttpClient client,
        string token,
        Guid id
    )
    {
        using var response = await client.GetQuoteAsync(token, id);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.ReadElementAsync();
    }

    public static async Task<JsonElement> ListQuotesOkAsync(
        this HttpClient client,
        string token,
        string? search = null,
        Guid? customerId = null,
        int? page = null
    )
    {
        using var response = await client.ListQuotesAsync(token, search, customerId, page);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    /// <summary>Teste özgü müşteri kartı açar ve kimliğini döndürür.</summary>
    public static async Task<Guid> CreateCustomerIdAsync(
        this HttpClient client,
        string token,
        string title
    ) => (await client.CreateCustomerOkAsync(token, new { title })).Id();

    /// <summary>Yalnız zorunlu alanlarla oluşturma gövdesi.</summary>
    public static Dictionary<string, object?> RequiredBody(
        Guid customerId,
        string subject,
        string amount = "1.000,00"
    ) =>
        new(StringComparer.Ordinal)
        {
            ["customerId"] = customerId,
            ["subject"] = subject,
            ["amount"] = amount,
        };

    /// <summary>
    /// Okunan tekliften tam düzenleme gövdesi: tutar tr-TR'ye çevrilir (yanıt değişmez kültürdedir), sürüm
    /// okunan sürümdür.
    /// </summary>
    public static Dictionary<string, object?> UpdateBodyFrom(JsonElement quote) =>
        new(StringComparer.Ordinal)
        {
            ["customerId"] = quote.GetProperty("customerId").GetGuid(),
            ["subject"] = quote.GetProperty("subject").GetString(),
            ["amount"] = TurkishAmount(quote.GetProperty("amount").GetString()!),
            ["quoteDate"] = quote.GetProperty("quoteDate").GetString(),
            ["validUntil"] = quote.OptionalString("validUntil"),
            ["assigneeId"] = quote.GetProperty("assigneeId").GetGuid(),
            ["note"] = quote.OptionalString("note"),
            ["version"] = quote.Version(),
        };

    /// <summary><c>1250000.50</c> → <c>1250000,50</c> (formun tr-TR girişi).</summary>
    public static string TurkishAmount(string invariant) => invariant.Replace('.', ',');

    public static Dictionary<string, object?> With(
        this Dictionary<string, object?> body,
        string field,
        object? value
    )
    {
        var copy = new Dictionary<string, object?>(body, StringComparer.Ordinal)
        {
            [field] = value,
        };
        return copy;
    }

    public static string Iso(this DateOnly date) =>
        date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Uygulamanın saatine göre kurumun bugünü.</summary>
    public static DateOnly Today(this ApiFactory factory) => OrganizationClock.Today(factory.Clock);

    public static int Year(this ApiFactory factory) =>
        OrganizationClock.Year(factory.Clock.GetUtcNow());

    public static string Number(this JsonElement quote) => quote.GetProperty("number").GetString()!;

    public static string Text(this JsonElement element, string name) =>
        element.GetProperty(name).GetString()!;

    public static JsonElement[] Items(this JsonElement page) =>
        [.. page.GetProperty("items").EnumerateArray()];

    public static Guid[] Ids(this JsonElement page) => [.. page.Items().Select(q => q.Id())];

    public static string[] Numbers(this JsonElement page) =>
        [.. page.Items().Select(q => q.Number())];

    /// <summary>Hata gövdesi, istek başına değişen <c>traceId</c> çıkarılarak.</summary>
    public static async Task<string> NotFoundBodyAsync(this HttpResponseMessage response)
    {
        using (response)
        {
            await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
            var json = System
                .Text.Json.Nodes.JsonNode.Parse(await response.Content.ReadAsStringAsync())!
                .AsObject();
            json.Remove("traceId");
            return json.ToJsonString();
        }
    }
}
