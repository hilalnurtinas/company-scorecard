using System.Globalization;
using System.Net;
using System.Text.Json;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Scorecard;

/// <summary>
/// Spec 0016 ucu için istek yardımcıları: karne, kartları, grafik ve projeksiyon ayları; bir işin dönemdeki
/// bekleyen satırı (kısmi tahsilattan kalan) ve "hiçbir şey yazılmadı" denetimi için kurumun tüm zincir
/// durumunun anlık görüntüsü.
/// </summary>
internal static class ScorecardRequests
{
    public const string BasePath = "/api/scorecard";

    public static Task<HttpResponseMessage> ScorecardAsync(this HttpClient client, string? token) =>
        client.SendAsync(HttpMethod.Get, BasePath, token);

    public static async Task<JsonElement> ScorecardOkAsync(this HttpClient client, string token)
    {
        using var response = await client.ScorecardAsync(token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    /// <summary>Ham yanıt metni (rollerin aynı değeri görmesi için birebir karşılaştırma).</summary>
    public static async Task<string> ScorecardTextAsync(this HttpClient client, string token)
    {
        using var response = await client.ScorecardAsync(token);
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        return text;
    }

    public static JsonElement TargetCard(this JsonElement scorecard) =>
        scorecard.GetProperty("target");

    public static JsonElement PipelineCard(this JsonElement scorecard) =>
        scorecard.GetProperty("pipeline");

    public static JsonElement IncomeCard(this JsonElement scorecard) =>
        scorecard.GetProperty("income");

    public static JsonElement OverdueCard(this JsonElement scorecard) =>
        scorecard.GetProperty("overdue");

    public static JsonElement[] ChartMonths(this JsonElement scorecard) =>
        [.. scorecard.GetProperty("months").EnumerateArray()];

    public static JsonElement[] Projection(this JsonElement scorecard) =>
        [.. scorecard.GetProperty("projection").EnumerateArray()];

    public static string[] Periods(this IEnumerable<JsonElement> months) =>
        [.. months.Select(m => m.GetProperty("period").GetString()!)];

    /// <summary>Grafikteki ay (<c>YYYY-AA</c>).</summary>
    public static JsonElement ChartMonth(this JsonElement scorecard, string period) =>
        scorecard.ChartMonths().Single(m => m.GetProperty("period").GetString() == period);

    /// <summary>Projeksiyondaki ay (<c>YYYY-AA</c>).</summary>
    public static JsonElement ProjectionMonth(this JsonElement scorecard, string period) =>
        scorecard.Projection().Single(m => m.GetProperty("period").GetString() == period);

    public static bool PastMonthChanged(this JsonElement month) =>
        month.GetProperty("pastMonthChanged").GetBoolean();

    /// <summary>Grafikte "Geçmiş ay değişti" işaretli aylar.</summary>
    public static string[] FlaggedPeriods(this JsonElement scorecard) =>
        scorecard.ChartMonths().Where(m => m.PastMonthChanged()).Periods();

    /// <summary>Nesnenin alan adları (yok olan alan yazılmaz).</summary>
    public static string[] PropertyNames(this JsonElement element) =>
        [.. element.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)];

    /// <summary>İşin verilen dönemdeki tek BEKLİYOR satırı (kısmi tahsilattan kalan satır dahil).</summary>
    public static async Task<Guid> PendingLineIdAsync(
        this ApiFactory factory,
        TestTenant tenant,
        Guid jobId,
        Period period
    )
    {
        var lines = await factory.LinesOfJobAsync(tenant, jobId);
        return lines.Single(l => l.Period == period && l.Status == RevenueLineStatus.Pending).Id;
    }

    /// <summary>
    /// Kurumun teklif, sürüm, iş, satır, geri alma, hedef, tarihçe, müşteri ve olay kayıtları (kimlik ve
    /// <c>xmin</c> sürümüyle) ve sayıları, tek metin: "karne hiçbir şey yazmaz" denetimi.
    /// </summary>
    public static async Task<string> ChainStateAsync(this ApiFactory factory, TestTenant tenant)
    {
        var state = string.Empty;
        await factory.WithTenantDbAsync(tenant, async db =>
        {
            var quotes = await db
                .Quotes.AsNoTracking()
                .OrderBy(q => q.Id)
                .Select(q => $"teklif {q.Id}|{q.Status}|{q.Version}")
                .ToListAsync();
            var lines = await db
                .RevenueLines.AsNoTracking()
                .OrderBy(l => l.Id)
                .Select(l => $"satır {l.Id}|{l.Status}|{l.Amount}|{l.Version}")
                .ToListAsync();
            var targets = await db
                .Targets.AsNoTracking()
                .OrderBy(t => t.Id)
                .Select(t => $"hedef {t.Id}|{t.Amount}|{t.Version}")
                .ToListAsync();
            var counts = string.Join(
                '|',
                await db.QuoteRevisions.CountAsync(),
                await db.Jobs.CountAsync(),
                await db.CollectionReversals.CountAsync(),
                await db.TargetChanges.CountAsync(),
                await db.Customers.CountAsync(),
                await db.EventLog.CountAsync(),
                await db.EventLog.MaxAsync(e => (long?)e.Sequence)
            );
            state = string.Join(
                '\n',
                quotes.Concat(lines).Concat(targets).Append("sayılar " + counts)
            );
        });
        return state;
    }

    public static string Amount(decimal value) => value.ToString("0", CultureInfo.InvariantCulture);

    /// <summary>Kendi kurumunda Sahip ve Finans oturumu ile bir müşteri (Collections yardımcısı).</summary>
    public static Task<(
        TestTenant Tenant,
        string Owner,
        string Finance,
        Guid Customer
    )> ScorecardTenantAsync(this HttpClient client, ApiFactory factory, string name) =>
        client.CollectionTenantAsync(factory, $"Karne {name}");
}
