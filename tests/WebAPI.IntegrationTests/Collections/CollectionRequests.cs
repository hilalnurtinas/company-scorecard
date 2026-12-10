using System.Globalization;
using System.Net;
using System.Text.Json;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace CompanyScorecard.WebAPI.IntegrationTests.Collections;

/// <summary>
/// Spec 0012 uçları için istek yardımcıları: liste, özet, satır, önizleme ve tahsilat; kazanılmış iş
/// kurma; satırların ve olayların veritabanından (kiracı bağlamıyla) okunması; Σ satır = sözleşme tutarı
/// denetimi; başka bir "bugün"le çalışan uygulama. Spec 0013: tahsilatı geri alma isteği ve geri alma
/// kayıtlarının veritabanından okunması.
/// </summary>
internal static class CollectionRequests
{
    public const string BasePath = "/api/revenue-lines";

    public static Task<HttpResponseMessage> ListLinesAsync(
        this HttpClient client,
        string? token,
        string? status = null,
        string? search = null,
        int? page = null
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

        if (page is { } p)
        {
            query.Add("page=" + p.ToString(CultureInfo.InvariantCulture));
        }

        var url = query.Count == 0 ? BasePath : BasePath + "?" + string.Join('&', query);
        return client.SendAsync(HttpMethod.Get, url, token);
    }

    public static async Task<JsonElement> ListLinesOkAsync(
        this HttpClient client,
        string token,
        string? status = null,
        string? search = null,
        int? page = null
    )
    {
        using var response = await client.ListLinesAsync(token, status, search, page);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    public static Task<HttpResponseMessage> CollectionSummaryAsync(
        this HttpClient client,
        string? token
    ) => client.SendAsync(HttpMethod.Get, BasePath + "/summary", token);

    public static async Task<JsonElement> CollectionSummaryOkAsync(
        this HttpClient client,
        string token
    )
    {
        using var response = await client.CollectionSummaryAsync(token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    public static Task<HttpResponseMessage> GetLineAsync(
        this HttpClient client,
        string? token,
        Guid id
    ) => client.SendAsync(HttpMethod.Get, $"{BasePath}/{id}", token);

    public static async Task<JsonElement> LineOkAsync(this HttpClient client, string token, Guid id)
    {
        using var response = await client.GetLineAsync(token, id);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    public static Task<HttpResponseMessage> PreviewCollectAsync(
        this HttpClient client,
        string? token,
        Guid id,
        string amount,
        DateOnly date
    ) =>
        client.SendAsync(
            HttpMethod.Get,
            $"{BasePath}/{id}/collect-preview?amount={Uri.EscapeDataString(amount)}&date={date.Iso()}",
            token
        );

    public static async Task<JsonElement> PreviewCollectOkAsync(
        this HttpClient client,
        string token,
        Guid id,
        string amount,
        DateOnly date
    )
    {
        using var response = await client.PreviewCollectAsync(token, id, amount, date);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    public static Task<HttpResponseMessage> CollectAsync(
        this HttpClient client,
        string? token,
        Guid id,
        object body
    ) => client.SendAsync(HttpMethod.Post, $"{BasePath}/{id}/collect", token, body);

    public static Dictionary<string, object?> CollectBody(
        string amount,
        DateOnly date,
        uint version,
        string? note = null
    ) =>
        new(StringComparer.Ordinal)
        {
            ["amount"] = amount,
            ["date"] = date.Iso(),
            ["note"] = note,
            ["version"] = version,
        };

    /// <summary>Satırın güncel sürümüyle tahsil eder, 200 bekler ve satır ayrıntısını döndürür.</summary>
    public static async Task<JsonElement> CollectOkAsync(
        this HttpClient client,
        string token,
        Guid lineId,
        string amount,
        DateOnly date,
        string? note = null
    )
    {
        var line = await client.LineOkAsync(token, lineId);
        using var response = await client.CollectAsync(
            token,
            lineId,
            CollectBody(amount, date, line.Version(), note)
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    public static Task<HttpResponseMessage> ReverseAsync(
        this HttpClient client,
        string? token,
        Guid id,
        object body
    ) => client.SendAsync(HttpMethod.Post, $"{BasePath}/{id}/reverse-collection", token, body);

    public static Dictionary<string, object?> ReverseBody(string? reason, uint version) =>
        new(StringComparer.Ordinal) { ["reason"] = reason, ["version"] = version };

    /// <summary>Satırın güncel sürümüyle tahsilatı geri alır, 200 bekler ve satır ayrıntısını döndürür.</summary>
    public static async Task<JsonElement> ReverseOkAsync(
        this HttpClient client,
        string token,
        Guid lineId,
        string reason
    )
    {
        var line = await client.LineOkAsync(token, lineId);
        using var response = await client.ReverseAsync(
            token,
            lineId,
            ReverseBody(reason, line.Version())
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    /// <summary>Kurumun geri alma kayıtları (veritabanından; zaman ve kimlik sırasıyla).</summary>
    public static async Task<List<CollectionReversal>> ReversalsAsync(
        this ApiFactory factory,
        TestTenant tenant
    )
    {
        List<CollectionReversal> reversals = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            reversals = await db
                .CollectionReversals.AsNoTracking()
                .OrderBy(r => r.ReversedAt)
                .ThenBy(r => r.Id)
                .ToListAsync()
        );
        return reversals;
    }

    /// <summary>
    /// Kendi kurumunda (Sahip) müşteri ve gönderilmiş teklif açar, <paramref name="wonDate"/>'te eşit taksitle
    /// (ya da tek seferlik) kazanır; teklif ve iş (satırlarıyla) döner.
    /// </summary>
    public static async Task<(JsonElement Quote, JsonElement Job)> WonJobAsync(
        this HttpClient client,
        string ownerToken,
        Guid customerId,
        string subject,
        DateOnly wonDate,
        string amount,
        int installments,
        string? startPeriod = null
    )
    {
        var sent = await client.SentAsync(
            ownerToken,
            customerId,
            subject,
            wonDate,
            wonDate,
            amount
        );
        var won =
            installments == 1
                ? await client.WinOkAsync(
                    ownerToken,
                    sent,
                    wonDate,
                    QuoteWinRequests.OneTime,
                    startPeriod: startPeriod
                )
                : await client.WinOkAsync(
                    ownerToken,
                    sent,
                    wonDate,
                    QuoteWinRequests.Equal,
                    installments,
                    startPeriod
                );
        return (won, await client.JobOkAsync(ownerToken, sent.Id()));
    }

    public static JsonElement[] JobLines(this JsonElement job) =>
        [.. job.GetProperty("lines").EnumerateArray()];

    public static Guid JobId(this JsonElement job) => job.GetProperty("id").GetGuid();

    /// <summary>İşin satırları (veritabanından; dönem ve oluşma sırasıyla).</summary>
    public static async Task<List<RevenueLine>> LinesOfJobAsync(
        this ApiFactory factory,
        TestTenant tenant,
        Guid jobId
    )
    {
        List<RevenueLine> lines = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            lines = await db
                .RevenueLines.AsNoTracking()
                .Where(l => l.JobId == jobId)
                .OrderBy(l => l.Period)
                .ThenBy(l => l.Sequence)
                .ToListAsync()
        );
        return lines;
    }

    /// <summary>Değişmez 2 (BR-6, BR-8): veritabanında işin satır toplamı = sözleşme tutarı.</summary>
    public static async Task ShouldKeepContractSumAsync(
        this ApiFactory factory,
        TestTenant tenant,
        Guid jobId
    )
    {
        decimal contract = 0;
        decimal sum = 0;
        await factory.WithTenantDbAsync(tenant, async db =>
        {
            contract = await db
                .Jobs.Where(j => j.Id == jobId)
                .Select(j => j.ContractAmount)
                .SingleAsync();
            sum = await db.RevenueLines.Where(l => l.JobId == jobId).SumAsync(l => l.Amount);
        });
        sum.ShouldBe(contract);
    }

    /// <summary>Satırın olayları (varlık ya da ilgili varlık olarak; eklenme sırasıyla).</summary>
    public static async Task<List<EventLogEntry>> LineEventsAsync(
        this ApiFactory factory,
        TestTenant tenant,
        Guid lineId
    )
    {
        List<EventLogEntry> events = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            events = await db
                .EventLog.AsNoTracking()
                .Where(e => e.EntityId == lineId || e.RelatedEntityId == lineId)
                .OrderBy(e => e.Sequence)
                .ToListAsync()
        );
        return events;
    }

    /// <summary>
    /// Kurumun satırlarının anlık görüntüsü (kimlik, tutar, durum, sürüm, tahsilat alanları) ve olay sayısı,
    /// tek metin: "hiçbir şey yazılmadı" denetimi.
    /// </summary>
    public static async Task<string> CollectionStateAsync(
        this ApiFactory factory,
        TestTenant tenant
    )
    {
        var state = string.Empty;
        await factory.WithTenantDbAsync(tenant, async db =>
        {
            var lines = await db.RevenueLines.AsNoTracking().OrderBy(l => l.Id).ToListAsync();
            var events = await db.EventLog.CountAsync();
            state = string.Join(
                '\n',
                lines
                    .Select(l =>
                        string.Join(
                            '|',
                            l.Id,
                            l.Amount.ToString(CultureInfo.InvariantCulture),
                            l.Status,
                            l.Version,
                            l.CollectedDate,
                            l.CollectedNote,
                            l.CollectedBy,
                            l.CollectedAt
                        )
                    )
                    .Append($"olay: {events}")
            );
        });
        return state;
    }

    /// <summary>
    /// Doğrudan veritabanına (kiracı bağlamıyla, domain fabrikalarıyla) <paramref name="jobs"/> teklif ve iş
    /// yazar: her iş <paramref name="installments"/> eşit taksit, <paramref name="startPeriod"/>'dan başlar.
    /// Yalnız bu amaçla açılmış kurumda kullanılır (iş ve teklif numaraları 1'den verilir; sayaç yok).
    /// </summary>
    public static async Task SeedJobsAsync(
        this ApiFactory factory,
        TestTenant tenant,
        int jobs,
        int installments,
        Period startPeriod,
        Func<int, string> customerTitle,
        decimal amount = 1_200m
    )
    {
        var now = factory.Clock.GetUtcNow();
        var wonDate = startPeriod.FirstDay;
        await factory.WithTenantDbAsync(tenant, async db =>
        {
            var customers = new Dictionary<string, Domain.Customers.Customer>(
                StringComparer.Ordinal
            );
            for (var i = 1; i <= jobs; i++)
            {
                var title = customerTitle(i);
                if (!customers.TryGetValue(title, out var customer))
                {
                    customer = Domain.Customers.Customer.Create(
                        tenant.OrganizationId,
                        title,
                        null,
                        null,
                        null,
                        [],
                        now
                    );
                    customers.Add(title, customer);
                    db.Customers.Add(customer);
                }

                var quote = Quote.Create(
                    tenant.OrganizationId,
                    new QuoteNumber(OrganizationClock.Year(now), i),
                    customer.Id,
                    tenant.UserId,
                    new QuoteContent(
                        $"Tohum {i}",
                        new QuoteAmount(amount),
                        OrganizationClock.Today(now),
                        null,
                        null
                    ),
                    now
                );
                db.Quotes.Add(quote);
                db.Jobs.Add(
                    Job.OpenFromQuote(
                        tenant.OrganizationId,
                        new JobNumber(i),
                        quote.Id,
                        customer.Id,
                        amount,
                        wonDate,
                        installments == 1
                            ? AllocationTemplate.OneTime
                            : AllocationTemplate.EqualInstallments,
                        installments == 1 ? null : installments,
                        startPeriod,
                        now
                    )
                );
            }

            await db.SaveChangesAsync();
        });
    }

    /// <summary>
    /// Aynı veritabanında, kurumun takvimine göre başka bir ana ayarlı saatle çalışan uygulama (gün dönümü
    /// ve ay sınırı senaryoları). Oturum bu uygulamanın kendi saatiyle açılmalıdır.
    /// </summary>
    public static WebApplicationFactory<Program> AtInstant(
        this ApiFactory factory,
        DateTimeOffset instant
    ) =>
        factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new FakeTimeProvider(instant));
            })
        );

    public static string? OptionalText(this JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    public static int? OptionalInt(this JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            ? value.GetInt32()
            : null;

    public static string[] Statuses(this JsonElement page) =>
        [.. page.Items().Select(i => i.Text("status"))];

    public static int OrganizationTotal(this JsonElement page) =>
        page.GetProperty("organizationTotal").GetInt32();

    /// <summary>Kendi kurumunda Sahip ve Finans oturumu ile bir müşteri.</summary>
    public static async Task<(
        TestTenant Tenant,
        string Owner,
        string Finance,
        Guid Customer
    )> CollectionTenantAsync(this HttpClient client, ApiFactory factory, string name)
    {
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"{name} {token}", UserRole.Owner);
        var finance = await factory.AddUserAsync(tenant, $"Finans {token}", UserRole.Finance);
        var owner = await client.TokenForAsync(factory, tenant);
        return (
            tenant,
            owner,
            await client.TokenForAsync(factory, finance),
            await client.CreateCustomerIdAsync(owner, $"Müşteri {name} {token}")
        );
    }
}
