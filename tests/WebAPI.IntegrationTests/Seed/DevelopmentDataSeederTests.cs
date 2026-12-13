using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using CompanyScorecard.Persistence.Contexts;
using CompanyScorecard.Persistence.Seed;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Testcontainers.PostgreSql;

namespace CompanyScorecard.WebAPI.IntegrationTests.Seed;

/// <summary>
/// B-21 (spec 0016, VERIFY round 1 F-1): geliştirme tohumu boş veritabanında çalışır. Örnek hedeflerin
/// zamanları İstanbul ofsetiyle kurulur; timestamptz'e yalnız UTC yazılabilir (Known trap 1). Spec 0025: demo
/// kurumunun (Boreas) geçmiş ayları zincirden akan gelirle dolu; olaylar kendi gününe tarihli. Kendi PostgreSQL
/// 17 konteyneri: tohum uydurma kurumlar ekler, paylaşılan test veritabanına dokunmaz. Saat 2026-12-11 09:00 UTC
/// (İstanbul 12:00).
/// </summary>
[Trait("Category", "Integration")]
public sealed class DevelopmentDataSeederTests : IAsyncLifetime
{
    private const string BoreasEmail = "ayse.demir@boreas.example";
    private const string VegaEmail = "mehmet.kaya@vega.example";
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 11);

    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:17")
        .WithDatabase("scorecard_seed")
        .WithUsername("scorecard_test")
        .WithPassword(RandomSecret())
        .Build();

    private readonly string _seedPassword = "T-" + RandomSecret();

    public Task InitializeAsync() => _database.StartAsync();

    public Task DisposeAsync() => _database.DisposeAsync().AsTask();

    [Fact]
    public async Task Seed_EmptyDatabase_WritesSampleTargetsWithoutError()
    {
        await using var factory = NewFactory();
        await SeedAsync(factory, migrate: true);

        await using var connection = await OpenAsync();
        (await CountAsync(connection, "targets")).ShouldBe(7);
        (await CountAsync(connection, "target_changes")).ShouldBe(8);
    }

    // CB-1, CB-2, PB-2 (Kasım/Aralık gerçekleşeni aynen).
    [Fact]
    public async Task Seed_PastMonths_CollectedFromChainWithinTargetBands()
    {
        await using var factory = NewFactory();
        await SeedAsync(factory, migrate: true);
        var scorecard = await ScorecardAsync(factory);

        (string Period, int Low, int High)[] bands =
        [
            ("2026-07", 90, 95),
            ("2026-08", 105, 115),
            ("2026-09", 85, 95),
            ("2026-10", 105, 115),
        ];
        foreach (var (period, low, high) in bands)
        {
            var month = Month(scorecard, period);
            var actual = Whole(month.GetProperty("actualWhole"));
            var target = Whole(month.GetProperty("targetWhole"));
            actual.ShouldBeGreaterThan(0m, period);
            (actual * 100m / target).ShouldBeInRange(low, high, $"{period}: {actual} / {target}");
        }

        Whole(Month(scorecard, "2026-11").GetProperty("actualWhole")).ShouldBe(416_667m);
        Whole(Month(scorecard, "2026-12").GetProperty("actualWhole")).ShouldBe(250_000m);

        await using var connection = await OpenAsync();
        var boreas = await OrganizationIdAsync(connection, BoreasEmail);

        // Her tahsil edilmiş satır kazanılmış bir teklifin işinde; tahsilat kazanmadan önce değil.
        (
            await ScalarAsync(
                connection,
                """
                SELECT count(*) FROM revenue_lines l
                JOIN jobs j ON j.id = l.job_id
                JOIN quotes q ON q.id = j.quote_id
                WHERE l.organization_id = @org AND l.status = 'Collected'
                  AND (q.status <> 'Won' OR l.collected_date < j.won_date)
                """,
                boreas
            )
        ).ShouldBe(0L);

        // Temmuz–Ekim'in her ayında zincirden en az bir tahsilat.
        (
            await ScalarAsync(
                connection,
                """
                SELECT count(DISTINCT date_trunc('month', l.collected_date)) FROM revenue_lines l
                WHERE l.organization_id = @org AND l.status = 'Collected'
                  AND l.collected_date >= DATE '2026-07-01' AND l.collected_date < DATE '2026-11-01'
                """,
                boreas
            )
        ).ShouldBe(4L);

        // İş ve Gelir Planı: işler bekleyen satırlarıyla da görünür.
        (
            await ScalarAsync(
                connection,
                "SELECT count(*) FROM revenue_lines WHERE organization_id = @org AND status = 'Pending'",
                boreas
            )
        ).ShouldBeGreaterThan(0L);
    }

    // CB-1 üst sınır (plan A-2): ayın son günü çalıştırmasında da bantlar ve Kasım/Aralık aynı.
    [Fact]
    public async Task Seed_LastDayOfDecember_PastMonthsStillWithinTargetBands()
    {
        await using var factory = NewFactory(
            new DateTimeOffset(2026, 12, 31, 9, 0, 0, TimeSpan.Zero)
        );
        await SeedAsync(factory, migrate: true);
        var scorecard = await ScorecardAsync(factory);

        (string Period, int Low, int High)[] bands =
        [
            ("2026-07", 90, 95),
            ("2026-08", 105, 115),
            ("2026-09", 85, 95),
            ("2026-10", 105, 115),
        ];
        foreach (var (period, low, high) in bands)
        {
            var month = Month(scorecard, period);
            var actual = Whole(month.GetProperty("actualWhole"));
            var target = Whole(month.GetProperty("targetWhole"));
            (actual * 100m / target).ShouldBeInRange(low, high, $"{period}: {actual} / {target}");
        }

        Whole(Month(scorecard, "2026-11").GetProperty("actualWhole")).ShouldBe(416_667m);
        Whole(Month(scorecard, "2026-12").GetProperty("actualWhole")).ShouldBe(250_000m);
    }

    // CB-3, CB-4.
    [Fact]
    public async Task Seed_ProjectionAndPipeline_AreFilled()
    {
        await using var factory = NewFactory();
        await SeedAsync(factory, migrate: true);
        var scorecard = await ScorecardAsync(factory);

        var projection = scorecard.GetProperty("projection").EnumerateArray().ToArray();
        projection.Length.ShouldBe(3);
        foreach (var month in projection)
        {
            Whole(month.GetProperty("plannedWhole"))
                .ShouldBeGreaterThan(0m, month.GetProperty("period").GetString());
        }

        await using var connection = await OpenAsync();
        var boreas = await OrganizationIdAsync(connection, BoreasEmail);
        (
            await ScalarAsync(
                connection,
                "SELECT count(*) FROM quotes WHERE organization_id = @org AND status = 'Sent'",
                boreas
            )
        ).ShouldBeGreaterThanOrEqualTo(5L);
        (
            await DecimalAsync(
                connection,
                """
                SELECT coalesce(sum(r.amount), 0) FROM quotes q
                JOIN quote_revisions r ON r.quote_id = q.id AND r.revision_no = q.current_revision_no
                WHERE q.organization_id = @org AND q.status = 'Sent'
                """,
                boreas
            )
        ).ShouldBeGreaterThanOrEqualTo(1_000_000m);

        var firstOfMonth = new DateOnly(Today.Year, Today.Month, 1);
        (
            await ScalarAsync(
                connection,
                "SELECT count(*) FROM quotes WHERE organization_id = @org AND status = 'Won' AND closed_date < @first",
                boreas,
                firstOfMonth
            )
        ).ShouldBeGreaterThanOrEqualTo(4L);
        (
            await ScalarAsync(
                connection,
                "SELECT count(*) FROM quotes WHERE organization_id = @org AND status = 'Lost' AND closed_date < @first",
                boreas,
                firstOfMonth
            )
        ).ShouldBeGreaterThanOrEqualTo(2L);
    }

    // CB-5.
    [Fact]
    public async Task Seed_IncomeExceedsExpenses_MostPastMonths()
    {
        await using var factory = NewFactory();
        await SeedAsync(factory, migrate: true);
        var scorecard = await ScorecardAsync(factory);

        await using var connection = await OpenAsync();
        var boreas = await OrganizationIdAsync(connection, BoreasEmail);
        var profitable = 0;
        foreach (var month in new[] { 7, 8, 9, 10, 11 })
        {
            var first = new DateOnly(2026, month, 1);
            var expense = await DecimalAsync(
                connection,
                """
                SELECT coalesce(sum(amount), 0) FROM expenses
                WHERE organization_id = @org AND date >= @first AND date < @next
                """,
                boreas,
                first,
                first.AddMonths(1)
            );
            var income = Whole(Month(scorecard, $"2026-{month:00}").GetProperty("actualWhole"));
            if (income > expense)
            {
                profitable++;
            }
        }

        profitable.ShouldBeGreaterThanOrEqualTo(3);
        (
            await DecimalAsync(
                connection,
                "SELECT max(amount) FROM expenses WHERE organization_id = @org AND description = 'Aylık maaşlar'",
                boreas
            )
        ).ShouldBe(190_000m);
    }

    // CB-6, PB-3.
    [Fact]
    public async Task Seed_Events_DatedOnOwnDay_OnlyTargetCorrectionFlagged()
    {
        await using var factory = NewFactory();
        await SeedAsync(factory, migrate: true);
        var scorecard = await ScorecardAsync(factory);

        scorecard
            .GetProperty("months")
            .EnumerateArray()
            .Where(m => m.GetProperty("pastMonthChanged").GetBoolean())
            .Select(m => m.GetProperty("period").GetString())
            .ToArray()
            .ShouldBe(["2026-11"]);

        await using var connection = await OpenAsync();
        var boreas = await OrganizationIdAsync(connection, BoreasEmail);

        // Teklif geçişi ve tahsilat olayları kendi gününde (İstanbul) yazılmış.
        (
            await ScalarAsync(
                connection,
                """
                SELECT count(*) FROM event_log
                WHERE organization_id = @org
                  AND type IN ('Sent', 'RevisionSent', 'Won', 'Lost', 'Abandoned', 'Collected')
                  AND (occurred_at AT TIME ZONE 'Europe/Istanbul')::date <> date
                """,
                boreas
            )
        ).ShouldBe(0L);
        (
            await ScalarAsync(
                connection,
                """
                SELECT count(*) FROM event_log
                WHERE organization_id = @org AND type = 'Collected' AND past_month_correction = true
                """,
                boreas
            )
        ).ShouldBe(0L);

        // Oluşturma olayı teklifin (R0) tarihinde.
        (
            await ScalarAsync(
                connection,
                """
                SELECT count(*) FROM event_log e
                JOIN quote_revisions r ON r.quote_id = e.entity_id AND r.revision_no = 0
                WHERE e.organization_id = @org AND e.type = 'Created'
                  AND (e.occurred_at AT TIME ZONE 'Europe/Istanbul')::date <> r.quote_date
                """,
                boreas
            )
        ).ShouldBe(0L);

        // PB-3: bugünden ileri olay ya da kayıt yok.
        var latest = await connection.QuerySingleAsync<DateTime>(
            "SELECT max(occurred_at) FROM event_log"
        );
        new DateTimeOffset(
            DateTime.SpecifyKind(latest, DateTimeKind.Utc)
        ).ShouldBeLessThanOrEqualTo(Now);
        (
            await ScalarAsync(
                connection,
                """
                SELECT (SELECT count(*) FROM revenue_lines WHERE collected_date > @today)
                     + (SELECT count(*) FROM jobs WHERE won_date > @today)
                     + (SELECT count(*) FROM quotes WHERE sent_date > @today OR closed_date > @today)
                     + (SELECT count(*) FROM quote_revisions WHERE quote_date > @today)
                     + (SELECT count(*) FROM expenses WHERE date > @today)
                """,
                null,
                Today
            )
        ).ShouldBe(0L);
    }

    // PB-1.
    [Fact]
    public async Task Seed_SecondRun_AddsNothing()
    {
        await using var factory = NewFactory();
        await SeedAsync(factory, migrate: true);
        await using var connection = await OpenAsync();
        var before = await SnapshotAsync(connection);

        await SeedAsync(factory, migrate: false);

        (await SnapshotAsync(connection)).ShouldBe(before);
    }

    // PB-2: diğer kurum ve Boreas'ın mevcut örnekleri.
    [Fact]
    public async Task Seed_OtherOrganizations_Unchanged()
    {
        await using var factory = NewFactory();
        await SeedAsync(factory, migrate: true);
        await using var connection = await OpenAsync();
        var vega = await OrganizationIdAsync(connection, VegaEmail);
        var boreas = await OrganizationIdAsync(connection, BoreasEmail);

        (await CountForAsync(connection, "customers", vega)).ShouldBe(12L);
        (await CountForAsync(connection, "quotes", vega)).ShouldBe(4L);
        (await CountForAsync(connection, "jobs", vega)).ShouldBe(0L);
        (await CountForAsync(connection, "expenses", vega)).ShouldBe(0L);
        (await CountForAsync(connection, "targets", vega)).ShouldBe(0L);

        // Boreas'ın mevcut örnekleri: ilk 8 teklif aynı sırada ve aynı durumlarla.
        var statuses = await connection.QueryListAsync<string>(
            "SELECT status FROM quotes WHERE organization_id = @org ORDER BY sequence LIMIT 8",
            boreas
        );
        statuses.ShouldBe(["Lost", "Sent", "Sent", "Abandoned", "Revised", "Draft", "Won", "Won"]);
        (await CountForAsync(connection, "customers", boreas)).ShouldBe(12L);
        (await CountForAsync(connection, "targets", boreas)).ShouldBe(7L);
    }

    // Demo ekibi: Boreas'ta sahip dışında bir Satış ve bir Finans kullanıcısı; Vega'da yalnız sahip.
    [Fact]
    public async Task Seed_Boreas_HasSalesAndFinanceMembers()
    {
        await using var factory = NewFactory();
        await SeedAsync(factory, migrate: true);
        await using var connection = await OpenAsync();
        var boreas = await OrganizationIdAsync(connection, BoreasEmail);
        var vega = await OrganizationIdAsync(connection, VegaEmail);

        var roles = await connection.QueryListAsync<string>(
            "SELECT email || ':' || role::text FROM users WHERE organization_id = @org ORDER BY email",
            boreas
        );
        roles.Count.ShouldBe(3);
        roles.ShouldContain(r =>
            r.StartsWith("can.arslan@boreas.example:", StringComparison.Ordinal)
        );
        roles.ShouldContain(r =>
            r.StartsWith("deniz.yilmaz@boreas.example:", StringComparison.Ordinal)
        );
        (await CountForAsync(connection, "users", vega)).ShouldBe(1L);

        // Tekliflerin yarısı satışçı Can'ın; tahsilatları finansçı Deniz girer.
        var owners = await connection.QueryListAsync<string>(
            "SELECT u.email || ':' || count(*) FROM quotes q JOIN users u ON u.id = q.assignee_user_id "
                + "WHERE q.organization_id = @org GROUP BY u.email ORDER BY u.email",
            boreas
        );
        owners.ShouldBe(["ayse.demir@boreas.example:9", "can.arslan@boreas.example:9"]);
        var collectors = await connection.QueryListAsync<string>(
            "SELECT DISTINCT u.email FROM event_log e JOIN users u ON u.id = e.user_id "
                + "WHERE e.organization_id = @org AND e.type = 'Collected'",
            boreas
        );
        collectors.ShouldBe(["deniz.yilmaz@boreas.example"]);
    }

    private SeedFactory NewFactory(DateTimeOffset? now = null) =>
        new(_database.GetConnectionString(), _seedPassword, now ?? Now);

    private static async Task SeedAsync(SeedFactory factory, bool migrate)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        if (migrate)
        {
            await scope
                .ServiceProvider.GetRequiredService<ScorecardDbContext>()
                .Database.MigrateAsync();
        }

        await scope
            .ServiceProvider.GetRequiredService<DevelopmentDataSeeder>()
            .SeedAsync(CancellationToken.None);
    }

    private async Task<JsonElement> ScorecardAsync(SeedFactory factory)
    {
        using var client = factory.CreateClient();
        using var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { email = BoreasEmail, password = _seedPassword }
        );
        login.EnsureSuccessStatusCode();
        using var loginJson = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        var token = loginJson.RootElement.GetProperty("accessToken").GetString();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/scorecard");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    private static JsonElement Month(JsonElement scorecard, string period) =>
        scorecard
            .GetProperty("months")
            .EnumerateArray()
            .Single(m => m.GetProperty("period").GetString() == period);

    private static decimal Whole(JsonElement value) =>
        decimal.Parse(value.GetString()!, CultureInfo.InvariantCulture);

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(_database.GetConnectionString());
        await connection.OpenAsync();
        return connection;
    }

    private static async Task<Guid> OrganizationIdAsync(NpgsqlConnection connection, string email)
    {
        await using var command = new NpgsqlCommand(
            "SELECT organization_id FROM users WHERE email = @email",
            connection
        );
        command.Parameters.AddWithValue("email", email);
        return (Guid)(await command.ExecuteScalarAsync())!;
    }

    private static Task<long> CountForAsync(
        NpgsqlConnection connection,
        string table,
        Guid organizationId
    ) =>
        ScalarAsync(
            connection,
            $"SELECT count(*) FROM {table} WHERE organization_id = @org",
            organizationId
        );

    private static async Task<long> ScalarAsync(
        NpgsqlConnection connection,
        string sql,
        Guid? organizationId,
        DateOnly? day = null
    )
    {
        await using var command = Command(connection, sql, organizationId, day, null);
        return Convert.ToInt64(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }

    private static async Task<decimal> DecimalAsync(
        NpgsqlConnection connection,
        string sql,
        Guid organizationId,
        DateOnly? first = null,
        DateOnly? next = null
    )
    {
        await using var command = Command(connection, sql, organizationId, first, next);
        return Convert.ToDecimal(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }

    /// <summary>Parametreler: <c>@org</c>; <c>@first</c> ve <c>@today</c> (aynı gün); <c>@next</c>.</summary>
    private static NpgsqlCommand Command(
        NpgsqlConnection connection,
        string sql,
        Guid? organizationId,
        DateOnly? day,
        DateOnly? next
    )
    {
        var command = new NpgsqlCommand(sql, connection);
        if (organizationId is { } org)
        {
            command.Parameters.AddWithValue("org", org);
        }

        if (day is { } d)
        {
            command.Parameters.AddWithValue("first", d);
            command.Parameters.AddWithValue("today", d);
        }

        if (next is { } n)
        {
            command.Parameters.AddWithValue("next", n);
        }

        return command;
    }

    private static async Task<string> SnapshotAsync(NpgsqlConnection connection)
    {
        string[] tables =
        [
            "organizations",
            "users",
            "customers",
            "quotes",
            "quote_revisions",
            "jobs",
            "revenue_lines",
            "event_log",
            "targets",
            "target_changes",
            "expenses",
            "expense_recurrences",
        ];
        var counts = new List<string>();
        foreach (var table in tables)
        {
            counts.Add($"{table}={await CountAsync(connection, table)}");
        }

        return string.Join(", ", counts);
    }

    private static async Task<long> CountAsync(NpgsqlConnection connection, string table)
    {
        await using var command = new NpgsqlCommand($"SELECT count(*) FROM {table}", connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static string RandomSecret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

    private sealed class SeedFactory(
        string connectionString,
        string seedPassword,
        DateTimeOffset now
    ) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Default", connectionString);
            builder.UseSetting("Jwt:SigningKey", RandomSecret() + RandomSecret());
            builder.UseSetting(DevelopmentDataSeeder.PasswordKey, seedPassword);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new FakeTimeProvider(now));
            });
        }
    }
}

/// <summary>Tohum testinin küçük Npgsql okuma yardımcıları.</summary>
internal static class SeedSql
{
    public static async Task<T> QuerySingleAsync<T>(this NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    public static async Task<List<T>> QueryListAsync<T>(
        this NpgsqlConnection connection,
        string sql,
        Guid organizationId
    )
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("org", organizationId);
        await using var reader = await command.ExecuteReaderAsync();
        var list = new List<T>();
        while (await reader.ReadAsync())
        {
            list.Add(reader.GetFieldValue<T>(0));
        }

        return list;
    }
}
