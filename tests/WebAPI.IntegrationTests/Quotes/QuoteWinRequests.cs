using System.Net;
using System.Text.Json;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0011 uçları için istek yardımcıları: kazanma, önizleme, teklifin işi; işlerin, satırların ve iş
/// sayacının veritabanından (kiracı bağlamıyla) okunması ve "hiçbir şey yazılmadı" denetimi.
/// </summary>
internal static class QuoteWinRequests
{
    public const string OneTime = "one_time";
    public const string Equal = "equal_installments";
    public const string Recurring = "recurring";
    public const string Manual = "manual";

    public static Task<HttpResponseMessage> WinQuoteAsync(
        this HttpClient client,
        string? token,
        Guid id,
        object body
    ) => client.SendAsync(HttpMethod.Post, $"{QuoteRequests.BasePath}/{id}/win", token, body);

    /// <summary>Önizleme (spec 0032 plan R2: GET → POST, aynı alanlar gövdede).</summary>
    public static Task<HttpResponseMessage> PreviewWinAsync(
        this HttpClient client,
        string? token,
        Guid id,
        DateOnly date,
        string template,
        int? installments,
        string startPeriod
    ) =>
        client.PreviewWinBodyAsync(
            token,
            id,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["date"] = date.Iso(),
                ["template"] = template,
                ["installments"] = installments,
                ["startPeriod"] = startPeriod,
            }
        );

    /// <summary>Önizleme, gövde olduğu gibi (elle satırlar için).</summary>
    public static Task<HttpResponseMessage> PreviewWinBodyAsync(
        this HttpClient client,
        string? token,
        Guid id,
        object body
    ) =>
        client.SendAsync(
            HttpMethod.Post,
            $"{QuoteRequests.BasePath}/{id}/win-preview",
            token,
            body
        );

    public static Task<HttpResponseMessage> GetJobAsync(
        this HttpClient client,
        string? token,
        Guid id
    ) => client.SendAsync(HttpMethod.Get, $"{QuoteRequests.BasePath}/{id}/job", token);

    public static Dictionary<string, object?> WinBody(
        DateOnly date,
        uint version,
        string template = OneTime,
        int? installments = null,
        string? startPeriod = null
    ) =>
        new(StringComparer.Ordinal)
        {
            ["date"] = date.Iso(),
            ["template"] = template,
            ["installments"] = installments,
            ["startPeriod"] = startPeriod ?? Period.FromDate(date).ToString(),
            ["version"] = version,
        };

    /// <summary>Elle şablon kazanma gövdesi (spec 0032): satırlar istekteki sırayla (dönem, tr-TR tutar).</summary>
    public static Dictionary<string, object?> ManualBody(
        DateOnly date,
        uint version,
        params (string Period, string Amount)[] lines
    ) =>
        new(StringComparer.Ordinal)
        {
            ["date"] = date.Iso(),
            ["template"] = Manual,
            ["lines"] = Lines(lines),
            ["version"] = version,
        };

    /// <summary>Elle şablon önizleme gövdesi (sürümsüz).</summary>
    public static Dictionary<string, object?> ManualPreviewBody(
        DateOnly date,
        params (string Period, string Amount)[] lines
    ) =>
        new(StringComparer.Ordinal)
        {
            ["date"] = date.Iso(),
            ["template"] = Manual,
            ["lines"] = Lines(lines),
        };

    /// <summary>Kazanma gövdesinin sürümsüz hâli (önizleme; spec 0032 plan R2).</summary>
    public static Dictionary<string, object?> PreviewBodyOf(Dictionary<string, object?> winBody)
    {
        var body = new Dictionary<string, object?>(winBody, StringComparer.Ordinal);
        body.Remove("version");
        return body;
    }

    private static List<Dictionary<string, string>> Lines(
        IEnumerable<(string Period, string Amount)> lines
    ) =>
        [
            .. lines.Select(l => new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["period"] = l.Period,
                ["amount"] = l.Amount,
            }),
        ];

    /// <summary>Elle şablonla kazanır, 200 bekler ve teklifi döndürür.</summary>
    public static async Task<JsonElement> WinManualOkAsync(
        this HttpClient client,
        string token,
        JsonElement quote,
        DateOnly date,
        params (string Period, string Amount)[] lines
    )
    {
        using var response = await client.WinQuoteAsync(
            token,
            quote.Id(),
            ManualBody(date, quote.Version(), lines)
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    /// <summary>Önizler (gövde olduğu gibi), 200 bekler ve önizlemeyi döndürür.</summary>
    public static async Task<JsonElement> PreviewBodyOkAsync(
        this HttpClient client,
        string token,
        Guid id,
        object body
    )
    {
        using var response = await client.PreviewWinBodyAsync(token, id, body);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    /// <summary>Kazanır, 200 bekler ve teklifi döndürür.</summary>
    public static async Task<JsonElement> WinOkAsync(
        this HttpClient client,
        string token,
        JsonElement quote,
        DateOnly date,
        string template = OneTime,
        int? installments = null,
        string? startPeriod = null
    )
    {
        using var response = await client.WinQuoteAsync(
            token,
            quote.Id(),
            WinBody(date, quote.Version(), template, installments, startPeriod)
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    public static async Task<JsonElement> JobOkAsync(
        this HttpClient client,
        string token,
        Guid quoteId
    )
    {
        using var response = await client.GetJobAsync(token, quoteId);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    public static async Task<JsonElement> PreviewOkAsync(
        this HttpClient client,
        string token,
        Guid id,
        DateOnly date,
        string template,
        int? installments,
        string startPeriod
    )
    {
        using var response = await client.PreviewWinAsync(
            token,
            id,
            date,
            template,
            installments,
            startPeriod
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    /// <summary>Teklifin işleri (satırlarıyla; en fazla bir olmalı).</summary>
    public static async Task<List<Job>> JobsForQuoteAsync(
        this ApiFactory factory,
        TestTenant tenant,
        Guid quoteId
    )
    {
        List<Job> jobs = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            jobs = await db
                .Jobs.AsNoTracking()
                .Include(j => j.Lines)
                .Where(j => j.QuoteId == quoteId)
                .ToListAsync()
        );
        return jobs;
    }

    /// <summary>Kurumun iş, satır ve olay sayıları ile iş sayacı (yoksa <c>null</c>).</summary>
    public static async Task<(int Jobs, int Lines, int Events, int? Counter)> TenantStateAsync(
        this ApiFactory factory,
        TestTenant tenant
    )
    {
        (int, int, int, int?) state = default;
        await factory.WithTenantDbAsync(tenant, async db =>
            state = (
                await db.Jobs.CountAsync(),
                await db.RevenueLines.CountAsync(),
                await db.EventLog.CountAsync(),
                await db.JobCounters.Select(c => (int?)c.Last).SingleOrDefaultAsync()
            )
        );
        return state;
    }

    /// <summary>
    /// "Hiçbir şey yazılmadı" (AC-3, AC-8, AC-13): teklif (durum, sürüm dahil) aynı; teklifin işi yok;
    /// kurumun iş, satır, olay sayısı ve iş sayacı değişmedi.
    /// </summary>
    public static async Task ShouldBeUnchangedAsync(
        this ApiFactory factory,
        HttpClient client,
        string ownerToken,
        TestTenant tenant,
        JsonElement quote,
        (int Jobs, int Lines, int Events, int? Counter) before
    )
    {
        (await client.GetQuoteOkAsync(ownerToken, quote.Id()))
            .GetRawText()
            .ShouldBe(quote.GetRawText());
        (await factory.JobsForQuoteAsync(tenant, quote.Id())).ShouldBeEmpty();
        (await factory.TenantStateAsync(tenant)).ShouldBe(before);
    }

    /// <summary>Tarihin dönemi, kaydırılmış: <c>YYYY-AA</c>.</summary>
    public static string Month(this DateOnly date, int addMonths = 0) =>
        Period.FromDate(date).AddMonths(addMonths).ToString();
}
