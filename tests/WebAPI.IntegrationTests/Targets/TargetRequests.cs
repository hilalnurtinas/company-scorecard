using System.Globalization;
using System.Net;
using System.Text.Json;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Targets;

/// <summary>
/// Spec 0015 uçları için istek yardımcıları: yıl tablosu, ay ve çeyrek paneli, hedef koyma ve kaldırma;
/// hedeflerin, tarihçenin ve hedef olaylarının veritabanından (kiracı bağlamıyla) okunması ve "hiçbir şey
/// yazılmadı" denetimi için kurumun hedef durumunun anlık görüntüsü.
/// </summary>
internal static class TargetRequests
{
    public const string BasePath = "/api/targets";

    public const string AmountInvalidMessage = "Hedef 0'dan büyük, kuruşsuz bir tutar olmalı.";

    public const string AmountTooLargeMessage = "Hedef en fazla ₺999.999.999.999 olabilir.";

    public static string Segment(TargetScope scope) =>
        scope == TargetScope.Month ? "months" : "quarters";

    public static Task<HttpResponseMessage> TargetYearAsync(
        this HttpClient client,
        string? token,
        int? year = null
    ) =>
        client.SendAsync(
            HttpMethod.Get,
            year is { } y
                ? $"{BasePath}?year={y.ToString(CultureInfo.InvariantCulture)}"
                : BasePath,
            token
        );

    public static async Task<JsonElement> TargetYearOkAsync(
        this HttpClient client,
        string token,
        int? year = null
    )
    {
        using var response = await client.TargetYearAsync(token, year);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    public static Task<HttpResponseMessage> TargetDetailAsync(
        this HttpClient client,
        string? token,
        int year,
        TargetScope scope,
        int index
    ) => client.SendAsync(HttpMethod.Get, Path(year, scope, index), token);

    public static async Task<JsonElement> TargetDetailOkAsync(
        this HttpClient client,
        string token,
        int year,
        TargetScope scope,
        int index
    )
    {
        using var response = await client.TargetDetailAsync(token, year, scope, index);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    public static Dictionary<string, object?> SetBody(string? amount, uint? version) =>
        new(StringComparer.Ordinal) { ["amount"] = amount, ["version"] = version };

    public static Task<HttpResponseMessage> SetTargetAsync(
        this HttpClient client,
        string? token,
        int year,
        TargetScope scope,
        int index,
        string? amount,
        uint? version
    ) =>
        client.SendAsync(HttpMethod.Put, Path(year, scope, index), token, SetBody(amount, version));

    /// <summary>Panelin güncel sürümüyle hedefi koyar ya da değiştirir, 200 bekler ve paneli döndürür.</summary>
    public static async Task<JsonElement> SetTargetOkAsync(
        this HttpClient client,
        string token,
        int year,
        TargetScope scope,
        int index,
        string amount
    )
    {
        var detail = await client.TargetDetailOkAsync(token, year, scope, index);
        using var response = await client.SetTargetAsync(
            token,
            year,
            scope,
            index,
            amount,
            detail.OptionalVersion()
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    public static Task<HttpResponseMessage> RemoveTargetAsync(
        this HttpClient client,
        string? token,
        int year,
        TargetScope scope,
        int index,
        uint version
    ) =>
        client.SendAsync(
            HttpMethod.Delete,
            $"{Path(year, scope, index)}?version={version.ToString(CultureInfo.InvariantCulture)}",
            token
        );

    /// <summary>Panelin güncel sürümüyle hedefi kaldırır, 200 bekler ve paneli döndürür.</summary>
    public static async Task<JsonElement> RemoveTargetOkAsync(
        this HttpClient client,
        string token,
        int year,
        TargetScope scope,
        int index
    )
    {
        var detail = await client.TargetDetailOkAsync(token, year, scope, index);
        using var response = await client.RemoveTargetAsync(
            token,
            year,
            scope,
            index,
            detail.Version()
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    public static uint? OptionalVersion(this JsonElement element) =>
        element.TryGetProperty("version", out var value) && value.ValueKind == JsonValueKind.Number
            ? value.GetUInt32()
            : null;

    public static string? Optional(this JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
            ? value.GetString()
            : null;

    public static JsonElement Month(this JsonElement year, int month) =>
        year.GetProperty("months")[month - 1];

    public static JsonElement Quarter(this JsonElement year, int quarter) =>
        year.GetProperty("quarters")[quarter - 1];

    public static int[] SelectableYears(this JsonElement year) =>
        [.. year.GetProperty("selectableYears").EnumerateArray().Select(y => y.GetInt32())];

    public static JsonElement YearTotal(this JsonElement year) => year.GetProperty("total");

    public static JsonElement[] History(this JsonElement detail) =>
        [.. detail.GetProperty("history").EnumerateArray()];

    /// <summary>Tarihçe satırları kısa biçimde: tür, eski değer, yeni değer, geçmiş ay işareti.</summary>
    public static (string Kind, string? Previous, string? Value, bool Past)[] HistoryRows(
        this JsonElement detail
    ) =>
        [
            .. detail
                .History()
                .Select(h =>
                    (
                        h.GetProperty("kind").GetString()!,
                        h.Optional("previous"),
                        h.Optional("value"),
                        h.GetProperty("pastMonthCorrection").GetBoolean()
                    )
                ),
        ];

    /// <summary>Kurumun hedef kayıtları (veritabanından; kapsam ve sırayla).</summary>
    public static async Task<List<Target>> TargetsAsync(this ApiFactory factory, TestTenant tenant)
    {
        List<Target> targets = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            targets = await db
                .Targets.AsNoTracking()
                .OrderBy(t => t.Year)
                .ThenBy(t => t.Scope)
                .ThenBy(t => t.Index)
                .ToListAsync()
        );
        return targets;
    }

    /// <summary>Kurumun tarihçe satırları (veritabanından; ekleme sırasıyla).</summary>
    public static async Task<List<TargetChange>> TargetChangesAsync(
        this ApiFactory factory,
        TestTenant tenant
    )
    {
        List<TargetChange> changes = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            changes = await db.TargetChanges.AsNoTracking().OrderBy(c => c.Sequence).ToListAsync()
        );
        return changes;
    }

    /// <summary>Kurumun "Hedef değişti" olayları (veritabanından; ekleme sırasıyla).</summary>
    public static async Task<List<EventLogEntry>> TargetEventsAsync(
        this ApiFactory factory,
        TestTenant tenant
    )
    {
        List<EventLogEntry> events = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            events = await db
                .EventLog.AsNoTracking()
                .Where(e => e.Type == EventLogType.TargetChanged)
                .OrderBy(e => e.Sequence)
                .ToListAsync()
        );
        return events;
    }

    /// <summary>
    /// Kurumun hedefleri (kimlik, dönem, tutar, sürüm), tarihçe satırları ve olay sayısı, tek metin:
    /// "hiçbir şey yazılmadı" denetimi.
    /// </summary>
    public static async Task<string> TargetStateAsync(this ApiFactory factory, TestTenant tenant)
    {
        var state = string.Empty;
        await factory.WithTenantDbAsync(tenant, async db =>
        {
            var targets = await db.Targets.AsNoTracking().OrderBy(t => t.Id).ToListAsync();
            var changes = await db.TargetChanges.AsNoTracking().OrderBy(c => c.Id).ToListAsync();
            var events = await db.EventLog.CountAsync();
            state = string.Join(
                '\n',
                targets
                    .Select(t =>
                        string.Join(
                            '|',
                            t.Id,
                            t.Year,
                            t.Scope,
                            t.Index,
                            t.Amount?.ToString(CultureInfo.InvariantCulture),
                            t.Version
                        )
                    )
                    .Concat(
                        changes.Select(c =>
                            string.Join(
                                '|',
                                c.Id,
                                c.TargetId,
                                c.PreviousAmount?.ToString(CultureInfo.InvariantCulture),
                                c.Amount?.ToString(CultureInfo.InvariantCulture),
                                c.PastMonthCorrection
                            )
                        )
                    )
                    .Append($"olay: {events}")
            );
        });
        return state;
    }

    /// <summary>Kendi kurumunda Sahip oturumu (hedefler başka testlerden etkilenmez).</summary>
    public static async Task<(TestTenant Tenant, string Owner)> TargetTenantAsync(
        this HttpClient client,
        ApiFactory factory,
        string name
    )
    {
        var tenant = await factory.AddTenantAsync(
            $"{name} {CustomerRequests.NewToken()}",
            Domain.Users.UserRole.Owner
        );
        return (tenant, await client.TokenForAsync(factory, tenant));
    }

    private static string Path(int year, TargetScope scope, int index) =>
        string.Create(CultureInfo.InvariantCulture, $"{BasePath}/{year}/{Segment(scope)}/{index}");
}
