using System.Globalization;
using System.Net;
using System.Text.Json;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Expenses;

/// <summary>Spec 0019 uçları için test istekleri ve okuma yardımcıları.</summary>
internal static class ExpenseRequests
{
    public const string BasePath = "/api/expenses";

    public static Task<HttpResponseMessage> MonthAsync(
        this HttpClient client,
        string? token,
        string? period = null
    ) =>
        client.SendAsync(
            HttpMethod.Get,
            period is null ? BasePath : $"{BasePath}?period={period}",
            token
        );

    public static async Task<JsonElement> MonthOkAsync(
        this HttpClient client,
        string token,
        string? period = null
    )
    {
        using var response = await client.MonthAsync(token, period);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    public static Dictionary<string, object?> Body(
        string? date,
        Guid? categoryId,
        string? amount,
        string? description = null,
        bool repeat = false,
        string? endPeriod = null
    ) =>
        new(StringComparer.Ordinal)
        {
            ["date"] = date,
            ["categoryId"] = categoryId,
            ["amount"] = amount,
            ["description"] = description,
            ["repeatMonthly"] = repeat,
            ["endPeriod"] = endPeriod,
        };

    public static Task<HttpResponseMessage> CreateAsync(
        this HttpClient client,
        string? token,
        object body
    ) => client.SendAsync(HttpMethod.Post, BasePath, token, body);

    public static async Task<JsonElement> CreateOkAsync(
        this HttpClient client,
        string token,
        string date,
        Guid categoryId,
        string amount,
        string? description = null,
        bool repeat = false,
        string? endPeriod = null
    )
    {
        using var response = await client.CreateAsync(
            token,
            Body(date, categoryId, amount, description, repeat, endPeriod)
        );
        response.StatusCode.ShouldBe(
            HttpStatusCode.Created,
            await response.Content.ReadAsStringAsync()
        );
        return await response.ReadElementAsync();
    }

    public static Task<HttpResponseMessage> UpdateAsync(
        this HttpClient client,
        string? token,
        Guid id,
        string? date,
        Guid? categoryId,
        string? amount,
        string? description,
        uint version
    ) =>
        client.SendAsync(
            HttpMethod.Put,
            $"{BasePath}/{id}",
            token,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["date"] = date,
                ["categoryId"] = categoryId,
                ["amount"] = amount,
                ["description"] = description,
                ["version"] = version,
            }
        );

    public static Task<HttpResponseMessage> DeleteAsync(
        this HttpClient client,
        string? token,
        Guid id,
        uint version
    ) =>
        client.SendAsync(
            HttpMethod.Delete,
            $"{BasePath}/{id}?version={version.ToString(CultureInfo.InvariantCulture)}",
            token
        );

    public static Task<HttpResponseMessage> ConfirmAsync(
        this HttpClient client,
        string? token,
        Guid recurrenceId,
        string period
    ) =>
        client.SendAsync(
            HttpMethod.Post,
            $"/api/expense-recurrences/{recurrenceId}/periods/{period}/confirm",
            token
        );

    public static Task<HttpResponseMessage> SkipAsync(
        this HttpClient client,
        string? token,
        Guid recurrenceId,
        string period
    ) =>
        client.SendAsync(
            HttpMethod.Post,
            $"/api/expense-recurrences/{recurrenceId}/periods/{period}/skip",
            token
        );

    public static Task<HttpResponseMessage> RecurrenceAsync(
        this HttpClient client,
        string? token,
        Guid id
    ) => client.SendAsync(HttpMethod.Get, $"/api/expense-recurrences/{id}", token);

    public static Task<HttpResponseMessage> UpdateRecurrenceAsync(
        this HttpClient client,
        string? token,
        Guid id,
        Guid? categoryId,
        string? amount,
        string? description,
        string? endPeriod,
        uint version
    ) =>
        client.SendAsync(
            HttpMethod.Put,
            $"/api/expense-recurrences/{id}",
            token,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["categoryId"] = categoryId,
                ["amount"] = amount,
                ["description"] = description,
                ["endPeriod"] = endPeriod,
                ["version"] = version,
            }
        );

    public static Task<HttpResponseMessage> EndRecurrenceAsync(
        this HttpClient client,
        string? token,
        Guid id,
        string period,
        uint version
    ) =>
        client.SendAsync(
            HttpMethod.Post,
            $"/api/expense-recurrences/{id}/end",
            token,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["period"] = period,
                ["version"] = version,
            }
        );

    public static Task<HttpResponseMessage> CategoriesAsync(
        this HttpClient client,
        string? token
    ) => client.SendAsync(HttpMethod.Get, "/api/expense-categories", token);

    public static async Task<JsonElement> CategoriesOkAsync(this HttpClient client, string token)
    {
        using var response = await client.CategoriesAsync(token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.ReadElementAsync()).GetProperty("categories");
    }

    public static Task<HttpResponseMessage> CreateCategoryAsync(
        this HttpClient client,
        string? token,
        string? name
    ) =>
        client.SendAsync(
            HttpMethod.Post,
            "/api/expense-categories",
            token,
            new Dictionary<string, object?> { ["name"] = name }
        );

    public static Task<HttpResponseMessage> RenameCategoryAsync(
        this HttpClient client,
        string? token,
        Guid id,
        string? name
    ) =>
        client.SendAsync(
            HttpMethod.Put,
            $"/api/expense-categories/{id}",
            token,
            new Dictionary<string, object?> { ["name"] = name }
        );

    public static Task<HttpResponseMessage> DeleteCategoryAsync(
        this HttpClient client,
        string? token,
        Guid id
    ) => client.SendAsync(HttpMethod.Delete, $"/api/expense-categories/{id}", token);

    /// <summary>Kategori adı → kimlik.</summary>
    public static async Task<Dictionary<string, Guid>> CategoryIdsAsync(
        this HttpClient client,
        string token
    ) =>
        (await client.CategoriesOkAsync(token))
            .EnumerateArray()
            .ToDictionary(c => c.GetProperty("name").GetString()!, c => c.Id());

    public static Guid Id(this JsonElement element) => element.GetProperty("id").GetGuid();

    public static uint Ver(this JsonElement element) => element.GetProperty("version").GetUInt32();

    public static string Str(this JsonElement element, string name) =>
        element.GetProperty(name).GetString()!;

    public static IEnumerable<JsonElement> Items(this JsonElement element, string name) =>
        element.GetProperty(name).EnumerateArray();

    /// <summary>Ay listesinin (tarih, kategori, kuruşsuz tutar, açıklama) satırları.</summary>
    public static IReadOnlyList<(
        string Date,
        string Category,
        string Whole,
        string? Description
    )> Rows(this JsonElement month) =>
        [
            .. month
                .Items("expenses")
                .Select(e =>
                    (
                        e.Str("date"),
                        e.Str("categoryName"),
                        e.Str("amountWhole"),
                        e.TryGetProperty("description", out var d)
                        && d.ValueKind == JsonValueKind.String
                            ? d.GetString()
                            : null
                    )
                ),
        ];

    /// <summary>Kurumun gider olayları (tür, geçmiş ay işareti), oluş sırasıyla.</summary>
    public static async Task<IReadOnlyList<EventLogEntry>> ExpenseEventsAsync(
        this ApiFactory factory,
        TestTenant tenant
    )
    {
        IReadOnlyList<EventLogEntry> events = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            events = await db
                .EventLog.AsNoTracking()
                .Where(e =>
                    e.EntityType == EventLogEntry.ExpenseEntityType
                    || e.EntityType == EventLogEntry.ExpenseRecurrenceEntityType
                )
                .OrderBy(e => e.Sequence)
                .ToListAsync()
        );
        return events;
    }

    /// <summary>Kurumun gider sayısı (veritabanından).</summary>
    public static async Task<int> ExpenseCountAsync(this ApiFactory factory, TestTenant tenant)
    {
        var count = 0;
        await factory.WithTenantDbAsync(tenant, async db => count = await db.Expenses.CountAsync());
        return count;
    }

    public static async Task<(TestTenant Tenant, string Owner)> ExpenseTenantAsync(
        this HttpClient client,
        ApiFactory factory,
        string name,
        Domain.Users.UserRole role = Domain.Users.UserRole.Owner
    )
    {
        var tenant = await factory.AddTenantAsync($"{name} {CustomerRequests.NewToken()}", role);
        return (tenant, await client.TokenForAsync(factory, tenant));
    }
}
