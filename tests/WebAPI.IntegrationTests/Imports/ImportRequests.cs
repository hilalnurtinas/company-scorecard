using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Imports;

/// <summary>Spec 0021: müşteri aktarım uçları (çok parçalı dosya gönderimi) ve doğrulama yardımcıları.</summary>
internal static class ImportRequests
{
    public const string BasePath = "/api/customer-imports";
    public const string XlsxType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static readonly string[] Headers =
    [
        "Unvan",
        "Yetkili kişi",
        "E-posta",
        "Telefon",
        "Etiketler",
    ];

    public static Task<HttpResponseMessage> PreviewAsync(
        this HttpClient client,
        string? token,
        byte[] file,
        string fileName = "musteriler.xlsx"
    ) => client.PostFileAsync($"{BasePath}/preview", token, file, fileName);

    public static Task<HttpResponseMessage> ImportAsync(
        this HttpClient client,
        string? token,
        byte[] file,
        string fileName = "musteriler.xlsx"
    ) => client.PostFileAsync(BasePath, token, file, fileName);

    public static Task<HttpResponseMessage> TemplateAsync(this HttpClient client, string? token) =>
        client.SendAsync(HttpMethod.Get, $"{BasePath}/template", token);

    public static async Task<JsonElement> PreviewOkAsync(
        this HttpClient client,
        string token,
        byte[] file
    )
    {
        using var response = await client.PreviewAsync(token, file);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    /// <summary>Önizleme ya da aktarım yanıtındaki hatalar "C14: …" biçiminde.</summary>
    public static string[] Errors(this JsonElement result) =>
        [
            .. result
                .GetProperty("errors")
                .EnumerateArray()
                .Select(e =>
                    $"{e.GetProperty("cell").GetString()}: {e.GetProperty("message").GetString()}"
                ),
        ];

    public static async Task<int> CustomerCountAsync(this ApiFactory factory, TestTenant tenant)
    {
        var count = 0;
        await factory.WithTenantDbAsync(tenant, async db =>
            count = await db.Customers.CountAsync()
        );
        return count;
    }

    public static async Task<IReadOnlyList<EventLogEntry>> ImportEventsAsync(
        this ApiFactory factory,
        TestTenant tenant
    )
    {
        IReadOnlyList<EventLogEntry> events = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            events = await db
                .EventLog.AsNoTracking()
                .Where(e => e.EntityType == EventLogEntry.CustomerImportEntityType)
                .ToListAsync()
        );
        return events;
    }

    private static async Task<HttpResponseMessage> PostFileAsync(
        this HttpClient client,
        string url,
        string? token,
        byte[] file,
        string fileName
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        var content = new MultipartFormDataContent();
        var part = new ByteArrayContent(file);
        part.Headers.ContentType = new MediaTypeHeaderValue(XlsxType);
        content.Add(part, "file", fileName);
        request.Content = content;
        return await client.SendAsync(request);
    }
}
