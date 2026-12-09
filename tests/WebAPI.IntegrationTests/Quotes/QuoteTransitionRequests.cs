using System.Net;
using System.Text.Json;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0007 uçları için istek yardımcıları: geçiş, geçmiş, özet, durum süzgeçli liste ve olay kaydının
/// veritabanından (kiracı bağlamıyla) okunması.
/// </summary>
internal static class QuoteTransitionRequests
{
    public const string SummaryPath = QuoteRequests.BasePath + "/summary";

    public static Task<HttpResponseMessage> TransitionQuoteAsync(
        this HttpClient client,
        string? token,
        Guid id,
        object body
    ) =>
        client.SendAsync(
            HttpMethod.Post,
            $"{QuoteRequests.BasePath}/{id}/transitions",
            token,
            body
        );

    public static Task<HttpResponseMessage> GetHistoryAsync(
        this HttpClient client,
        string? token,
        Guid id
    ) => client.SendAsync(HttpMethod.Get, $"{QuoteRequests.BasePath}/{id}/history", token);

    public static Task<HttpResponseMessage> GetSummaryAsync(
        this HttpClient client,
        string? token,
        Guid? customerId = null,
        string? extraQuery = null
    )
    {
        var query = new List<string>();
        if (customerId is not null)
        {
            query.Add($"customerId={customerId}");
        }

        if (extraQuery is not null)
        {
            query.Add(extraQuery);
        }

        var url = query.Count == 0 ? SummaryPath : SummaryPath + "?" + string.Join('&', query);
        return client.SendAsync(HttpMethod.Get, url, token);
    }

    public static Task<HttpResponseMessage> ListByStatusAsync(
        this HttpClient client,
        string? token,
        string? status,
        string? search = null,
        Guid? customerId = null
    )
    {
        var query = new List<string>();
        if (status is not null)
        {
            query.Add("status=" + Uri.EscapeDataString(status));
        }

        if (search is not null)
        {
            query.Add("search=" + Uri.EscapeDataString(search));
        }

        if (customerId is not null)
        {
            query.Add($"customerId={customerId}");
        }

        var url =
            query.Count == 0
                ? QuoteRequests.BasePath
                : QuoteRequests.BasePath + "?" + string.Join('&', query);
        return client.SendAsync(HttpMethod.Get, url, token);
    }

    public static async Task<JsonElement> ListByStatusOkAsync(
        this HttpClient client,
        string token,
        string? status,
        string? search = null,
        Guid? customerId = null
    )
    {
        using var response = await client.ListByStatusAsync(token, status, search, customerId);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    public static Dictionary<string, object?> TransitionBody(
        string target,
        DateOnly date,
        uint version,
        string? lossReason = null,
        string? note = null
    ) =>
        new(StringComparer.Ordinal)
        {
            ["target"] = target,
            ["date"] = date.Iso(),
            ["version"] = version,
            ["lossReason"] = lossReason,
            ["note"] = note,
        };

    /// <summary>Geçiş yapar, 200 bekler ve teklifi döndürür.</summary>
    public static async Task<JsonElement> TransitionOkAsync(
        this HttpClient client,
        string token,
        JsonElement quote,
        string target,
        DateOnly date,
        string? lossReason = null,
        string? note = null
    )
    {
        using var response = await client.TransitionQuoteAsync(
            token,
            quote.Id(),
            TransitionBody(target, date, quote.Version(), lossReason, note)
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    public static async Task<JsonElement[]> HistoryOkAsync(
        this HttpClient client,
        string token,
        Guid id
    )
    {
        using var response = await client.GetHistoryAsync(token, id);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return [.. (await response.ReadElementAsync()).EnumerateArray()];
    }

    public static async Task<JsonElement> SummaryOkAsync(
        this HttpClient client,
        string token,
        Guid? customerId = null,
        string? extraQuery = null
    )
    {
        using var response = await client.GetSummaryAsync(token, customerId, extraQuery);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    /// <summary>Verilen teklif tarihiyle TASLAK teklif.</summary>
    public static Task<JsonElement> DraftAsync(
        this HttpClient client,
        string token,
        Guid customerId,
        string subject,
        DateOnly quoteDate,
        string amount = "1.000,00"
    ) =>
        client.CreateQuoteOkAsync(
            token,
            QuoteRequests
                .RequiredBody(customerId, subject, amount)
                .With("quoteDate", quoteDate.Iso())
        );

    /// <summary>TASLAK açar ve verilen tarihte gönderir.</summary>
    public static async Task<JsonElement> SentAsync(
        this HttpClient client,
        string token,
        Guid customerId,
        string subject,
        DateOnly quoteDate,
        DateOnly sentDate,
        string amount = "1.000,00"
    )
    {
        var draft = await client.DraftAsync(token, customerId, subject, quoteDate, amount);
        return await client.TransitionOkAsync(token, draft, "sent", sentDate);
    }

    public static DateOnly QuoteDate(this JsonElement quote) =>
        DateOnly.ParseExact(
            quote.GetProperty("quoteDate").GetString()!,
            "yyyy-MM-dd",
            System.Globalization.CultureInfo.InvariantCulture
        );

    public static bool Has(this JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null;

    /// <summary>Hata gövdesindeki alan hataları: (alan, mesaj) çiftleri.</summary>
    public static (string Field, string Message)[] FieldErrors(this JsonElement problem) =>
        [
            .. problem
                .GetProperty("errors")
                .EnumerateObject()
                .SelectMany(e => e.Value.EnumerateArray().Select(m => (e.Name, m.GetString()!))),
        ];

    /// <summary>Teklifin olay satırları (kiracı bağlamıyla, eklenme sırasıyla).</summary>
    public static async Task<List<Domain.EventLog.EventLogEntry>> EventsAsync(
        this ApiFactory factory,
        TestTenant tenant,
        Guid quoteId
    )
    {
        List<Domain.EventLog.EventLogEntry> events = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            events = await db
                .EventLog.AsNoTracking()
                .Where(e => e.EntityId == quoteId)
                .OrderBy(e => e.Sequence)
                .ToListAsync()
        );
        return events;
    }

    /// <summary>Kurumun tüm olay satırı sayısı.</summary>
    public static async Task<int> EventCountAsync(this ApiFactory factory, TestTenant tenant)
    {
        var count = 0;
        await factory.WithTenantDbAsync(tenant, async db => count = await db.EventLog.CountAsync());
        return count;
    }
}
