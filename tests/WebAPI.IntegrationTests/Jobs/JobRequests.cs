using System.Globalization;
using System.Net;
using System.Text.Json;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Jobs;

/// <summary>
/// Spec 0031 uçları için istek yardımcıları: işi tamamla ve iptal et; işin, satırlarının ve olaylarının
/// veritabanından (kiracı bağlamıyla) okunması; "hiçbir şey yazılmadı" anlık görüntüsü. Spec 0036: teklifsiz iş açma ve
/// önizlemesi, teklifsiz işlerin veritabanından okunması. Spec 0037: iş paneli okuması (<c>GET /api/jobs/{id}</c>).
/// </summary>
internal static class JobRequests
{
    public const string BasePath = "/api/jobs";

    public static readonly DateOnly WonDate = new(2026, 11, 5);

    public static Task<HttpResponseMessage> CompleteJobAsync(
        this HttpClient client,
        string? token,
        Guid jobId,
        object body
    ) => client.SendAsync(HttpMethod.Post, $"{BasePath}/{jobId}/complete", token, body);

    public static Task<HttpResponseMessage> CancelJobAsync(
        this HttpClient client,
        string? token,
        Guid jobId,
        object body
    ) => client.SendAsync(HttpMethod.Post, $"{BasePath}/{jobId}/cancel", token, body);

    /// <summary>Spec 0037: iş paneli (<c>GET /api/jobs/{id}</c>).</summary>
    public static Task<HttpResponseMessage> GetJobDetailAsync(
        this HttpClient client,
        string? token,
        Guid jobId
    ) => client.SendAsync(HttpMethod.Get, $"{BasePath}/{jobId}", token);

    /// <summary>İş panelini okur, 200 bekler ve yanıtı döndürür.</summary>
    public static async Task<JsonElement> JobDetailOkAsync(
        this HttpClient client,
        string token,
        Guid jobId
    )
    {
        using var response = await client.GetJobDetailAsync(token, jobId);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    /// <summary>İş panelinin olay türleri, sırasıyla.</summary>
    public static string[] EventTypes(this JsonElement detail) =>
        [.. detail.GetProperty("events").EnumerateArray().Select(e => e.Text("type"))];

    /// <summary>
    /// Tek kaynak (plan 0037 R4): iş panelinin <c>Job</c> alanları, aynı işin <c>Job</c> yanıtıyla (teklifin işi ya da
    /// geçiş yanıtı) bayt bayt aynıdır; panelde fazladan yalnız kaynak ve olay alanları vardır.
    /// </summary>
    public static void ShouldMatchJob(this JsonElement detail, JsonElement job)
    {
        foreach (var property in job.EnumerateObject())
        {
            detail.TryGetProperty(property.Name, out var value).ShouldBeTrue(property.Name);
            value.GetRawText().ShouldBe(property.Value.GetRawText(), property.Name);
        }

        var extra = new HashSet<string>(StringComparer.Ordinal)
        {
            "customerTitle",
            "quoteId",
            "quoteNumber",
            "subject",
            "events",
        };
        detail
            .EnumerateObject()
            .Select(p => p.Name)
            .Where(name => !job.TryGetProperty(name, out _))
            .ShouldAllBe(name => extra.Contains(name));
    }

    public static Dictionary<string, object?> CompleteBody(uint version) =>
        new(StringComparer.Ordinal) { ["version"] = version };

    public static Dictionary<string, object?> CancelBody(string? reason, uint version) =>
        new(StringComparer.Ordinal) { ["reason"] = reason, ["version"] = version };

    /// <summary>İşi güncel sürümüyle tamamlar, 200 bekler ve işi döndürür.</summary>
    public static async Task<JsonElement> CompleteJobOkAsync(
        this HttpClient client,
        string token,
        JsonElement job
    )
    {
        using var response = await client.CompleteJobAsync(
            token,
            job.JobId(),
            CompleteBody(job.Version())
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    /// <summary>İşi güncel sürümüyle iptal eder, 200 bekler ve işi döndürür.</summary>
    public static async Task<JsonElement> CancelJobOkAsync(
        this HttpClient client,
        string token,
        JsonElement job,
        string reason
    )
    {
        using var response = await client.CancelJobAsync(
            token,
            job.JobId(),
            CancelBody(reason, job.Version())
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    /// <summary>İşin tahsil edilmemiş tüm satırlarını tam tutarla bugün tahsil eder; işin güncel hâlini döndürür.</summary>
    public static async Task<JsonElement> CollectAllAsync(
        this HttpClient client,
        ApiFactory factory,
        string token,
        JsonElement quote,
        JsonElement job
    )
    {
        foreach (var line in job.JobLines().Where(l => l.Text("status") != "collected"))
        {
            await client.CollectOkAsync(
                token,
                line.Id(),
                line.Text("amount").Replace('.', ','),
                factory.Today()
            );
        }

        return await client.JobOkAsync(token, quote.Id());
    }

    /// <summary>Kendi kurumunda kazanılmış (2026-11-05, eşit taksit) iş: teklif ve iş.</summary>
    public static Task<(JsonElement Quote, JsonElement Job)> NewJobAsync(
        this HttpClient client,
        string owner,
        Guid customer,
        string subject,
        string amount = "3.000,00",
        int installments = 3
    ) => client.WonJobAsync(owner, customer, subject, WonDate, amount, installments);

    /// <summary>İş kaydı (veritabanından, izlenmeden).</summary>
    public static async Task<Job> StoredJobAsync(
        this ApiFactory factory,
        TestTenant tenant,
        Guid jobId
    )
    {
        Job job = null!;
        await factory.WithTenantDbAsync(tenant, async db =>
            job = await db.Jobs.AsNoTracking().SingleAsync(j => j.Id == jobId)
        );
        return job;
    }

    /// <summary>İşin olayları (varlık iş; eklenme sırasıyla).</summary>
    public static async Task<List<EventLogEntry>> JobEventsAsync(
        this ApiFactory factory,
        TestTenant tenant,
        Guid jobId
    )
    {
        List<EventLogEntry> events = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            events = await db
                .EventLog.AsNoTracking()
                .Where(e => e.EntityType == EventLogEntry.JobEntityType && e.EntityId == jobId)
                .OrderBy(e => e.Sequence)
                .ToListAsync()
        );
        return events;
    }

    /// <summary>
    /// "Hiçbir şey yazılmadı" denetimi: kurumun işleri (durum, kapanış alanları, gerekçe, sürüm), satırları
    /// (<see cref="CollectionRequests.CollectionStateAsync"/>) ve olay sayısı tek metinde.
    /// </summary>
    public static async Task<string> JobStateAsync(this ApiFactory factory, TestTenant tenant)
    {
        var jobs = string.Empty;
        await factory.WithTenantDbAsync(tenant, async db =>
        {
            var rows = await db.Jobs.AsNoTracking().OrderBy(j => j.Id).ToListAsync();
            jobs = string.Join(
                '\n',
                rows.Select(j =>
                    string.Join(
                        '|',
                        j.Id,
                        j.Status,
                        j.ClosedOn,
                        j.ClosedAt,
                        j.ClosedBy,
                        j.CancelReason,
                        j.Version
                    )
                )
            );
        });
        return jobs + "\n" + await factory.CollectionStateAsync(tenant);
    }

    /// <summary>İşin satır özeti: (tahsil sayısı, tahsil tutarı, açık sayısı, açık tutarı).</summary>
    public static (int, string, int, string) LineSummary(this JsonElement job)
    {
        var summary = job.GetProperty("lineSummary");
        return (
            summary.GetProperty("collectedCount").GetInt32(),
            summary.Text("collectedAmount"),
            summary.GetProperty("openCount").GetInt32(),
            summary.Text("openAmount")
        );
    }

    /// <summary>Spec 0036: teklifsiz iş açma (<c>POST /api/jobs</c>).</summary>
    public static Task<HttpResponseMessage> CreateDirectJobAsync(
        this HttpClient client,
        string? token,
        object body
    ) => client.SendAsync(HttpMethod.Post, BasePath, token, body);

    /// <summary>Spec 0036: teklifsiz iş önizlemesi (<c>POST /api/jobs/preview</c>).</summary>
    public static Task<HttpResponseMessage> PreviewDirectJobAsync(
        this HttpClient client,
        string? token,
        object body
    ) => client.SendAsync(HttpMethod.Post, BasePath + "/preview", token, body);

    /// <summary>Teklifsiz iş gövdesi (elle şablon dışında başlangıç dönemi varsayılan olarak sözleşme ayı).</summary>
    public static Dictionary<string, object?> DirectJobBody(
        Guid customerId,
        string subject,
        DateOnly date,
        string amount,
        string template = QuoteWinRequests.OneTime,
        int? installments = null,
        string? startPeriod = null
    ) =>
        new(StringComparer.Ordinal)
        {
            ["customerId"] = customerId,
            ["subject"] = subject,
            ["date"] = date.Iso(),
            ["amount"] = amount,
            ["template"] = template,
            ["installments"] = installments,
            ["startPeriod"] = startPeriod ?? Domain.Common.Period.FromDate(date).ToString(),
        };

    /// <summary>Elle şablonlu teklifsiz iş gövdesi: satırlar istekteki sırayla (dönem, tr-TR tutar).</summary>
    public static Dictionary<string, object?> DirectManualBody(
        Guid customerId,
        string subject,
        DateOnly date,
        string amount,
        params (string Period, string Amount)[] lines
    ) =>
        new(StringComparer.Ordinal)
        {
            ["customerId"] = customerId,
            ["subject"] = subject,
            ["date"] = date.Iso(),
            ["amount"] = amount,
            ["template"] = QuoteWinRequests.Manual,
            ["lines"] = lines
                .Select(l => new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["period"] = l.Period,
                    ["amount"] = l.Amount,
                })
                .ToList(),
        };

    /// <summary>Açılış gövdesinin önizleme hâli (müşterisiz, konusuz).</summary>
    public static Dictionary<string, object?> DirectPreviewBodyOf(Dictionary<string, object?> body)
    {
        var preview = new Dictionary<string, object?>(body, StringComparer.Ordinal);
        preview.Remove("customerId");
        preview.Remove("subject");
        return preview;
    }

    /// <summary>Teklifsiz iş açar, 201 bekler ve yanıtı (id, number, firstLineId) döndürür.</summary>
    public static async Task<JsonElement> CreateDirectJobOkAsync(
        this HttpClient client,
        string token,
        object body
    )
    {
        using var response = await client.CreateDirectJobAsync(token, body);
        response.StatusCode.ShouldBe(
            HttpStatusCode.Created,
            await response.Content.ReadAsStringAsync()
        );
        return await response.ReadElementAsync();
    }

    /// <summary>Teklifsiz iş önizlemesi, 200 bekler.</summary>
    public static async Task<JsonElement> PreviewDirectJobOkAsync(
        this HttpClient client,
        string token,
        object body
    )
    {
        using var response = await client.PreviewDirectJobAsync(token, body);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    /// <summary>İş, satırlarıyla (veritabanından, izlenmeden).</summary>
    public static async Task<Job> StoredJobWithLinesAsync(
        this ApiFactory factory,
        TestTenant tenant,
        Guid jobId
    )
    {
        Job job = null!;
        await factory.WithTenantDbAsync(tenant, async db =>
            job = await db.Jobs.AsNoTracking().Include(j => j.Lines).SingleAsync(j => j.Id == jobId)
        );
        return job;
    }

    /// <summary>Kurumun teklif sayısı ve teklif/revizyon anlık görüntüsü (durum, sürüm): "hiçbir teklif değişmedi".</summary>
    public static async Task<string> QuoteStateAsync(this ApiFactory factory, TestTenant tenant)
    {
        var state = string.Empty;
        await factory.WithTenantDbAsync(tenant, async db =>
        {
            var quotes = await db.Quotes.AsNoTracking().OrderBy(q => q.Id).ToListAsync();
            var revisions = await db.QuoteRevisions.CountAsync();
            state = string.Join(
                '\n',
                quotes
                    .Select(q => string.Join('|', q.Id, q.Number, q.Status, q.Version))
                    .Append($"revizyon: {revisions}")
            );
        });
        return state;
    }

    public static string Invariant(decimal value) =>
        value.ToString("0.00", CultureInfo.InvariantCulture);
}
