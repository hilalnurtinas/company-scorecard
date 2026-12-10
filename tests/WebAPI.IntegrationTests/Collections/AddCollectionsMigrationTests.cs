using System.Security.Cryptography;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Customers;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Persistence.Contexts;
using CompanyScorecard.Persistence.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Testcontainers.PostgreSql;

namespace CompanyScorecard.WebAPI.IntegrationTests.Collections;

/// <summary>
/// Spec 0012 — AC-9 (plan R4: olay kaydı hâlâ salt ekleme), plan R6 (iş arama anahtarının SQL doldurması
/// C# katlamasıyla aynı) ve 1b (mevcut satırlara dönem, kimlik sırasıyla oluşma sırası). Kendi PostgreSQL 17
/// konteyneri: <c>AddJobs</c>'a kadar uygulanır, 0011 biçimli iş, satır ve olaylar eklenir,
/// <c>AddCollections</c> uygulanır.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AddCollectionsMigrationTests : IAsyncLifetime
{
    private const string PreviousMigration = "20261209105446_AddJobs";
    private const string CollectionsMigration = "20261209194833_AddCollections";

    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:17")
        .WithDatabase("scorecard_collections_migration")
        .WithUsername("scorecard_test")
        .WithPassword(Convert.ToHexString(RandomNumberGenerator.GetBytes(24)))
        .Build();

    public Task InitializeAsync() => _database.StartAsync();

    public Task DisposeAsync() => _database.DisposeAsync().AsTask();

    [Fact]
    public async Task AddCollections_EventLog_StillAppendOnly()
    {
        var organizationId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var jobs = new[]
        {
            (Id: Guid.NewGuid(), Sequence: 1),
            (Id: Guid.NewGuid(), Sequence: 1000),
        };

        // Satırlar karışık sırayla eklenir: oluşma sırası dönem, kimlik sırasıyla verilmelidir.
        var lineIds = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).Order().ToArray();
        var lines = new[]
        {
            (Id: lineIds[3], Job: jobs[0].Id, Period: new DateOnly(2026, 11, 1)),
            (Id: lineIds[1], Job: jobs[1].Id, Period: new DateOnly(2026, 12, 1)),
            (Id: lineIds[2], Job: jobs[0].Id, Period: new DateOnly(2026, 10, 1)),
            (Id: lineIds[0], Job: jobs[0].Id, Period: new DateOnly(2026, 11, 1)),
        };

        await using (var db = CreateContext())
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(PreviousMigration);
            await InsertLegacyRowsAsync(db, organizationId, userId, jobs, lines);
            await migrator.MigrateAsync(CollectionsMigration);
        }

        await using var connection = new NpgsqlConnection(_database.GetConnectionString());
        await connection.OpenAsync();

        // Mevcut olaylar korunur; yeni sütunları boştur.
        var events = await ReadEventsAsync(connection);
        events.Count.ShouldBe(2);
        events.ShouldAllBe(e =>
            e.ToStatus != null
            && e.Amount == null
            && e.RemainingAmount == null
            && e.Period == null
            && e.PastMonthCorrection == null
            && e.RelatedEntityId == null
        );
        events.Select(e => (e.Type, e.ToStatus)).ShouldBe([("Created", "Draft"), ("Won", "Won")]);

        // Tetikleyici hâlâ UPDATE, DELETE ve TRUNCATE'i reddeder (yeni sütunlarda da).
        foreach (
            var sql in new[]
            {
                "UPDATE event_log SET amount = 1",
                "UPDATE event_log SET to_status = NULL",
                "DELETE FROM event_log",
                "TRUNCATE event_log",
            }
        )
        {
            await using var command = new NpgsqlCommand(sql, connection);
            var error = await Should.ThrowAsync<PostgresException>(() =>
                command.ExecuteNonQueryAsync()
            );
            error.SqlState.ShouldBe("P0001", sql);
            error.MessageText.ShouldContain("append-only");
        }

        (await ReadEventsAsync(connection)).ShouldBe(events);

        // Teklif olayında to_status boş yazılamaz; satır olayında boş kalabilir.
        await using (
            var quoteEvent = InsertEvent(connection, organizationId, userId, "quote", null)
        )
        {
            var error = await Should.ThrowAsync<PostgresException>(() =>
                quoteEvent.ExecuteNonQueryAsync()
            );
            error.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);
            error.ConstraintName.ShouldBe("ck_event_log_quote_to_status");
        }

        await using (
            var lineEvent = InsertEvent(connection, organizationId, userId, "revenue_line", null)
        )
        {
            (await lineEvent.ExecuteNonQueryAsync()).ShouldBe(1);
        }

        // Mevcut satırlar: oluşma sırası dönem, kimlik sırasıyla; yeni satır en büyük değerden devam eder.
        var sequences = await ReadSequencesAsync(connection);
        sequences
            .OrderBy(s => s.Value)
            .Select(s => s.Key)
            .ShouldBe([lineIds[2], lineIds[0], lineIds[3], lineIds[1]]);
        sequences.Values.Order().ShouldBe([1L, 2L, 3L, 4L]);
        await using (
            var insert = new NpgsqlCommand(
                """
                INSERT INTO revenue_lines (id, organization_id, job_id, period, amount, status)
                VALUES (@id, @org, @job, DATE '2027-01-01', 5, 'Pending')
                RETURNING sequence
                """,
                connection
            )
        )
        {
            insert.Parameters.AddWithValue("id", Guid.NewGuid());
            insert.Parameters.AddWithValue("org", organizationId);
            insert.Parameters.AddWithValue("job", jobs[0].Id);
            ((long)(await insert.ExecuteScalarAsync())!).ShouldBe(5L);
        }

        // Tahsilat alanları durumla tutarlı olmalı (CHECK).
        await using (
            var inconsistent = new NpgsqlCommand(
                "UPDATE revenue_lines SET status = 'Collected' WHERE id = @id",
                connection
            )
        )
        {
            inconsistent.Parameters.AddWithValue("id", lineIds[0]);
            var error = await Should.ThrowAsync<PostgresException>(() =>
                inconsistent.ExecuteNonQueryAsync()
            );
            error.ConstraintName.ShouldBe("ck_revenue_lines_collected_fields");
        }

        // İş arama anahtarı katlanmış numaradır (C# katlamasıyla aynı).
        var keys = await ReadJobKeysAsync(connection);
        keys[jobs[0].Id].ShouldBe(("İŞ-001", "is-001"));
        keys[jobs[1].Id].ShouldBe(("İŞ-1000", "is-1000"));
        keys.Values.ShouldAllBe(k => k.SearchKey == CustomerText.Fold(k.Number));
    }

    /// <summary>
    /// Review round 1 F-4: tahsilat ya da satır olayı varken <c>Down</c> açık mesajla düşer ve hiçbir şeyi
    /// değiştirmez (migration hâlâ uygulanmış, satır ve olaylar yerinde).
    /// </summary>
    [Theory]
    [InlineData("collected-line")]
    [InlineData("line-event")]
    public async Task AddCollections_Down_WithCollection_FailsWithMessage(string data)
    {
        var organizationId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var job = (Id: Guid.NewGuid(), Sequence: 1);
        var lineId = Guid.NewGuid();
        await using (var db = CreateContext())
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(PreviousMigration);
            await InsertLegacyRowsAsync(
                db,
                organizationId,
                userId,
                [job],
                [(lineId, job.Id, new DateOnly(2026, 11, 1))]
            );
            await migrator.MigrateAsync(CollectionsMigration);
        }

        await using var connection = new NpgsqlConnection(_database.GetConnectionString());
        await connection.OpenAsync();
        if (data == "collected-line")
        {
            await using var collect = new NpgsqlCommand(
                """
                UPDATE revenue_lines SET status = 'Collected', collected_date = DATE '2026-11-20',
                    collected_by = @user, collected_at = now()
                WHERE id = @id
                """,
                connection
            );
            collect.Parameters.AddWithValue("user", userId);
            collect.Parameters.AddWithValue("id", lineId);
            (await collect.ExecuteNonQueryAsync()).ShouldBe(1);
        }
        else
        {
            await using var lineEvent = InsertEvent(
                connection,
                organizationId,
                userId,
                "revenue_line",
                null
            );
            (await lineEvent.ExecuteNonQueryAsync()).ShouldBe(1);
        }

        var eventsBefore = await ReadEventsAsync(connection);

        await using (var db = CreateContext())
        {
            var error = await Should.ThrowAsync<PostgresException>(() =>
                db.GetService<IMigrator>().MigrateAsync(PreviousMigration)
            );
            error.SqlState.ShouldBe("P0001");
            error.MessageText.ShouldBe(AddCollections.DownGuardMessage);
            (await db.Database.GetAppliedMigrationsAsync()).Last().ShouldBe(CollectionsMigration);
        }

        (await ReadEventsAsync(connection)).ShouldBe(eventsBefore);
        (await ReadSequencesAsync(connection)).Keys.ShouldBe([lineId]);
    }

    /// <summary>Review round 1 F-4: tahsilatsız veritabanında <c>Down</c> çalışır.</summary>
    [Fact]
    public async Task AddCollections_Down_WithoutCollection_Works()
    {
        var job = (Id: Guid.NewGuid(), Sequence: 1);
        await using var db = CreateContext();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(PreviousMigration);
        await InsertLegacyRowsAsync(
            db,
            Guid.NewGuid(),
            Guid.NewGuid(),
            [job],
            [(Guid.NewGuid(), job.Id, new DateOnly(2026, 11, 1))]
        );
        await migrator.MigrateAsync(CollectionsMigration);

        await migrator.MigrateAsync(PreviousMigration);

        (await db.Database.GetAppliedMigrationsAsync()).Last().ShouldBe(PreviousMigration);
        (
            await db
                .Database.SqlQueryRaw<int>(
                    """
                    SELECT count(*)::int AS "Value" FROM information_schema.columns
                    WHERE table_name = 'revenue_lines' AND column_name = 'collected_date'
                    """
                )
                .SingleAsync()
        ).ShouldBe(0);
    }

    /// <summary>
    /// Plan R6: migration doldurmasının SQL katlaması, iş numarası alfabesinin (İ, Ş, -, rakam) her
    /// karakterinde <see cref="CustomerText.Fold"/> ile aynıdır.
    /// </summary>
    [Fact]
    public async Task AddCollections_JobSearchKeySql_MatchesFold()
    {
        await using var connection = new NpgsqlConnection(_database.GetConnectionString());
        await connection.OpenAsync();
        string[] numbers =
        [
            .. new[] { 1, 9, 10, 99, 100, 999, 1000, 12345, 1234567 }.Select(n =>
                new JobNumber(n).ToString()
            ),
            "İŞ-0123456789",
        ];

        foreach (var number in numbers)
        {
            await using var command = new NpgsqlCommand(
                $"SELECT {AddCollections.JobSearchKeySql} FROM (SELECT @number::text AS number) AS jobs",
                connection
            );
            command.Parameters.AddWithValue("number", number);
            var folded = (string)(await command.ExecuteScalarAsync())!;
            folded.ShouldBe(CustomerText.Fold(number), number);
            folded.ShouldStartWith("is-");
        }
    }

    private ScorecardDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ScorecardDbContext>()
            .UseNpgsql(_database.GetConnectionString())
            .UseSnakeCaseNamingConvention()
            .Options;
        return new ScorecardDbContext(options, new NoTenant());
    }

    /// <summary>0011 şemasında (migration'dan önce) kurum, kullanıcı, müşteri, teklifler, işler, satırlar ve olaylar.</summary>
    private static async Task InsertLegacyRowsAsync(
        ScorecardDbContext db,
        Guid organizationId,
        Guid userId,
        (Guid Id, int Sequence)[] jobs,
        (Guid Id, Guid Job, DateOnly Period)[] lines
    )
    {
        var customerId = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO organizations (id, name, created_at)
            VALUES ({organizationId}, 'Tahsilat Göç A.Ş.', {Now});
            INSERT INTO users (id, organization_id, email, full_name, password_hash, role, created_at)
            VALUES ({userId}, {organizationId}, 'tahsilat.goc@m-test.example', 'Tahsilat Göç',
                'not-a-real-hash', 'Owner', {Now});
            INSERT INTO customers (id, organization_id, title, tags, title_key, search_key,
                created_at, updated_at)
            VALUES ({customerId}, {organizationId}, 'Göç Müşterisi', {Array.Empty<string>()},
                'göç müşterisi', 'goc musterisi', {Now}, {Now});
            """
        );

        foreach (var (jobId, sequence) in jobs)
        {
            var quoteId = Guid.NewGuid();
            var quoteNumber = $"TKF-2026-{sequence:000}";
            var jobNumber = new JobNumber(sequence).ToString();
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO quotes (id, organization_id, year, sequence, number, status, customer_id,
                    assignee_user_id, search_key, created_at, updated_at, sent_date, closed_date,
                    current_revision_no)
                VALUES ({quoteId}, {organizationId}, 2026, {sequence}, {quoteNumber}, 'Won',
                    {customerId}, {userId}, {quoteNumber}, {Now}, {Now},
                    {new DateOnly(2026, 10, 1)}, {new DateOnly(2026, 10, 5)}, 0);
                INSERT INTO quote_revisions (id, organization_id, quote_id, revision_no, subject,
                    amount, quote_date, valid_until, note, created_at, sent_date)
                VALUES ({Guid.NewGuid()}, {organizationId}, {quoteId}, 0, 'Göç', 300,
                    {new DateOnly(2026, 10, 1)}, NULL, NULL, {Now}, {new DateOnly(2026, 10, 1)});
                INSERT INTO jobs (id, organization_id, sequence, number, quote_id, customer_id,
                    contract_amount, won_date, status, template, installments, start_period,
                    created_at)
                VALUES ({jobId}, {organizationId}, {sequence}, {jobNumber}, {quoteId}, {customerId},
                    300, {new DateOnly(2026, 10, 5)}, 'Active', 'EqualInstallments', 3,
                    {new DateOnly(2026, 10, 1)}, {Now});
                """
            );
        }

        foreach (var (lineId, jobId, period) in lines)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO revenue_lines (id, organization_id, job_id, period, amount, status)
                VALUES ({lineId}, {organizationId}, {jobId}, {period}, 100, 'Pending');
                """
            );
        }

        var entityId = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO event_log (id, organization_id, entity_type, entity_id, type, from_status,
                to_status, date, user_id, occurred_at)
            VALUES ({Guid.NewGuid()}, {organizationId}, 'quote', {entityId}, 'Created', NULL,
                'Draft', NULL, {userId}, {Now});
            INSERT INTO event_log (id, organization_id, entity_type, entity_id, type, from_status,
                to_status, date, user_id, occurred_at, job_number, allocation_template, installments)
            VALUES ({Guid.NewGuid()}, {organizationId}, 'quote', {entityId}, 'Won', 'Sent', 'Won',
                {new DateOnly(2026, 10, 5)}, {userId}, {Now}, 'İŞ-001', 'EqualInstallments', 3);
            """
        );
    }

    private static NpgsqlCommand InsertEvent(
        NpgsqlConnection connection,
        Guid organizationId,
        Guid userId,
        string entityType,
        string? toStatus
    )
    {
        var command = new NpgsqlCommand(
            """
            INSERT INTO event_log (id, organization_id, entity_type, entity_id, type, to_status,
                user_id, occurred_at)
            VALUES (@id, @org, @entityType, @entity, 'Collected', @toStatus, @user, now())
            """,
            connection
        );
        command.Parameters.AddWithValue("id", Guid.NewGuid());
        command.Parameters.AddWithValue("org", organizationId);
        command.Parameters.AddWithValue("entityType", entityType);
        command.Parameters.AddWithValue("entity", Guid.NewGuid());
        command.Parameters.AddWithValue("toStatus", (object?)toStatus ?? DBNull.Value);
        command.Parameters.AddWithValue("user", userId);
        return command;
    }

    private static async Task<List<LegacyEvent>> ReadEventsAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT id, type, to_status, amount, remaining_amount, period, past_month_correction,
                related_entity_id
            FROM event_log ORDER BY sequence
            """,
            connection
        );
        await using var reader = await command.ExecuteReaderAsync();
        var events = new List<LegacyEvent>();
        while (await reader.ReadAsync())
        {
            events.Add(
                new LegacyEvent(
                    reader.GetGuid(0),
                    reader.GetString(1),
                    reader.IsDBNull(2) ? null : reader.GetString(2),
                    reader.IsDBNull(3) ? null : reader.GetDecimal(3),
                    reader.IsDBNull(4) ? null : reader.GetDecimal(4),
                    reader.IsDBNull(5) ? null : reader.GetFieldValue<DateOnly>(5),
                    reader.IsDBNull(6) ? null : reader.GetBoolean(6),
                    reader.IsDBNull(7) ? null : reader.GetGuid(7)
                )
            );
        }

        return events;
    }

    private static async Task<Dictionary<Guid, long>> ReadSequencesAsync(
        NpgsqlConnection connection
    )
    {
        await using var command = new NpgsqlCommand(
            "SELECT id, sequence FROM revenue_lines",
            connection
        );
        await using var reader = await command.ExecuteReaderAsync();
        var result = new Dictionary<Guid, long>();
        while (await reader.ReadAsync())
        {
            result.Add(reader.GetGuid(0), reader.GetInt64(1));
        }

        return result;
    }

    private static async Task<Dictionary<Guid, (string Number, string SearchKey)>> ReadJobKeysAsync(
        NpgsqlConnection connection
    )
    {
        await using var command = new NpgsqlCommand(
            "SELECT id, number, search_key FROM jobs",
            connection
        );
        await using var reader = await command.ExecuteReaderAsync();
        var result = new Dictionary<Guid, (string, string)>();
        while (await reader.ReadAsync())
        {
            result.Add(reader.GetGuid(0), (reader.GetString(1), reader.GetString(2)));
        }

        return result;
    }

    private sealed record LegacyEvent(
        Guid Id,
        string Type,
        string? ToStatus,
        decimal? Amount,
        decimal? RemainingAmount,
        DateOnly? Period,
        bool? PastMonthCorrection,
        Guid? RelatedEntityId
    );

    private sealed class NoTenant : ITenantContext
    {
        public Guid? OrganizationId => null;

        public Guid? UserId => null;
    }
}
