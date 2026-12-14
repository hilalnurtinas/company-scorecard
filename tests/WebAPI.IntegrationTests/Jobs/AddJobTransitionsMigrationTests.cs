using System.Security.Cryptography;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Customers;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.Persistence.Contexts;
using CompanyScorecard.Persistence.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Testcontainers.PostgreSql;

namespace CompanyScorecard.WebAPI.IntegrationTests.Jobs;

/// <summary>
/// Spec 0031 — plan R2, R3: <c>jobs</c> ve <c>revenue_lines</c> tetikleyicileri. Kapalı işin UPDATE'i (<c>SCJ03</c>) ve
/// kapalı işin satırının yazılması (<c>SCJ01</c>) reddedilir; tahsil bekleyen satırı olan iş TAMAMLANDI yapılamaz
/// (<c>SCJ02</c>); DELETE serbesttir (kurum silme yolu). Kapalı iş varken <c>Down</c> açık mesajla düşer (0012 F-4
/// deseni). Kendi PostgreSQL 17 konteyneri: tüm migration'lar uygulanır, kayıtlar domain fabrikalarıyla yazılır.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AddJobTransitionsMigrationTests : IAsyncLifetime
{
    private const string PreviousMigration = "20261213181634_AddCustomerDecisions";

    private static readonly DateTimeOffset Now = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 14);
    private static readonly DateOnly WonDate = new(2026, 11, 5);

    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:17")
        .WithDatabase("scorecard_job_transitions_migration")
        .WithUsername("scorecard_test")
        .WithPassword(Convert.ToHexString(RandomNumberGenerator.GetBytes(24)))
        .Build();

    public Task InitializeAsync() => _database.StartAsync();

    public Task DisposeAsync() => _database.DisposeAsync().AsTask();

    [Fact]
    public async Task AddJobTransitions_TriggersRejectClosedJobChanges()
    {
        await using (var db = CreateContext(null))
        {
            await db.Database.MigrateAsync();
        }

        var completed = await SeedJobAsync("Tamamlanan A.Ş.", close: "complete");
        var cancelled = await SeedJobAsync("İptal A.Ş.", close: "cancel");
        var active = await SeedJobAsync("Aktif A.Ş.", close: null);

        await using var connection = new NpgsqlConnection(_database.GetConnectionString());
        await connection.OpenAsync();

        // Durum dizesi olarak saklanır.
        (
            await ScalarAsync(connection, "SELECT status FROM jobs WHERE id = @id", completed.JobId)
        ).ShouldBe("Completed");
        (
            await ScalarAsync(connection, "SELECT status FROM jobs WHERE id = @id", cancelled.JobId)
        ).ShouldBe("Cancelled");
        (
            await ScalarAsync(connection, "SELECT status FROM jobs WHERE id = @id", active.JobId)
        ).ShouldBe("Active");

        // Kapalı iş değişmez (her sütun; geri açma dahil).
        foreach (var job in new[] { completed.JobId, cancelled.JobId })
        {
            foreach (
                var sql in new[]
                {
                    "UPDATE jobs SET cancel_reason = 'Değişti' WHERE id = @id",
                    "UPDATE jobs SET status = 'Active', closed_on = NULL, closed_at = NULL, closed_by = NULL, cancel_reason = NULL WHERE id = @id",
                    "UPDATE jobs SET closed_on = closed_on WHERE id = @id",
                }
            )
            {
                (await ErrorAsync(connection, sql, job)).ShouldBe("SCJ03", sql);
            }

            // Kapalı işin satırı yazılamaz; yeni satır eklenemez.
            (
                await ErrorAsync(
                    connection,
                    "UPDATE revenue_lines SET collected_note = 'x' WHERE job_id = @id",
                    job
                )
            ).ShouldBe("SCJ01");
            (
                await ErrorAsync(
                    connection,
                    """
                    INSERT INTO revenue_lines (id, organization_id, job_id, period, amount, status)
                    SELECT gen_random_uuid(), organization_id, id, DATE '2027-01-01', 1, 'Pending'
                    FROM jobs WHERE id = @id
                    """,
                    job
                )
            ).ShouldBe("SCJ01");
        }

        // Tahsil bekleyen satırı olan iş TAMAMLANDI yapılamaz.
        (
            await ErrorAsync(
                connection,
                "UPDATE jobs SET status = 'Completed', closed_on = DATE '2026-12-14', closed_at = now(), closed_by = (SELECT id FROM users WHERE organization_id = jobs.organization_id LIMIT 1) WHERE id = @id",
                active.JobId
            )
        ).ShouldBe("SCJ02");

        // Kapanış alanları CHECK'leri: AKTİF işte kapanış bilgisi, İPTAL'de gerekçesizlik reddedilir.
        (
            await ErrorAsync(
                connection,
                "UPDATE jobs SET closed_on = DATE '2026-12-14' WHERE id = @id",
                active.JobId
            )
        ).ShouldBe(PostgresErrorCodes.CheckViolation);

        // AKTİF işin satırı yazılabilir; DELETE serbesttir (kurum silme yolu).
        await ExecuteAsync(
            connection,
            "UPDATE revenue_lines SET collected_note = NULL WHERE job_id = @id",
            active.JobId
        );
        await ExecuteAsync(connection, "DELETE FROM jobs WHERE id = @id", completed.JobId);
        (
            await ScalarAsync(
                connection,
                "SELECT count(*)::text FROM revenue_lines WHERE job_id = @id",
                completed.JobId
            )
        ).ShouldBe("0");
        (
            await ScalarAsync(
                connection,
                "SELECT cancel_reason FROM jobs WHERE id = @id",
                cancelled.JobId
            )
        ).ShouldBe("Gerekçe İptal A.Ş.");
    }

    [Fact]
    public async Task AddJobTransitions_Down_GuardedWhenClosedJobExists()
    {
        await using (var db = CreateContext(null))
        {
            await db.GetService<IMigrator>().MigrateAsync();
            await SeedJobAsync("Aktif Göç A.Ş.", close: null);

            // Kapalı iş yokken geri dönüş çalışır, tetikleyiciler ve sütunlar kalkar; yeniden uygulanır.
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
            (await db.Database.GetAppliedMigrationsAsync()).Last().ShouldBe(PreviousMigration);
            await db.Database.MigrateAsync();
        }

        var closed = await SeedJobAsync("Kapalı Göç A.Ş.", close: "cancel");

        await using (var db = CreateContext(null))
        {
            var error = await Should.ThrowAsync<PostgresException>(() =>
                db.GetService<IMigrator>().MigrateAsync(PreviousMigration)
            );
            error.SqlState.ShouldBe("P0001");
            error.MessageText.ShouldBe(AddJobTransitions.DownGuardMessage);
            (await db.Database.GetAppliedMigrationsAsync())
                .Last()
                .ShouldEndWith("_AddJobTransitions");
        }

        await using var connection = new NpgsqlConnection(_database.GetConnectionString());
        await connection.OpenAsync();
        (
            await ScalarAsync(connection, "SELECT status FROM jobs WHERE id = @id", closed.JobId)
        ).ShouldBe("Cancelled");
    }

    /// <summary>
    /// Kurum, kullanıcı, müşteri, teklif ve iki taksitli iş (₺200); <paramref name="close"/> <c>complete</c> ise
    /// satırlar tahsil edilip iş tamamlanır, <c>cancel</c> ise iş iptal edilir (domain fabrikalarıyla).
    /// </summary>
    private async Task<(Guid OrganizationId, Guid JobId)> SeedJobAsync(string name, string? close)
    {
        var organization = Organization.Create(name, Now);
        var user = User.Create(
            organization.Id,
            $"u{Guid.NewGuid():N}@j-test.example",
            "Kapatan",
            "not-a-real-hash",
            UserRole.Finance,
            Now
        );
        var customer = Customer.Create(
            organization.Id,
            $"Müşteri {name}",
            null,
            null,
            null,
            [],
            Now
        );
        var quote = Quote.Create(
            organization.Id,
            new QuoteNumber(2026, 1),
            customer.Id,
            user.Id,
            new QuoteContent("Konu", new QuoteAmount(200m), new DateOnly(2026, 11, 1), null, null),
            Now
        );
        var job = Job.OpenFromQuote(
            organization.Id,
            new JobNumber(1),
            quote.Id,
            customer.Id,
            200m,
            WonDate,
            AllocationTemplate.EqualInstallments,
            2,
            new Period(2026, 11),
            Now
        );
        await using (var db = CreateContext(organization.Id))
        {
            db.Organizations.Add(organization);
            db.Users.Add(user);
            db.Customers.Add(customer);
            db.Quotes.Add(quote);
            db.Jobs.Add(job);
            await db.SaveChangesAsync();
        }

        if (close is null)
        {
            return (organization.Id, job.Id);
        }

        await using (var db = CreateContext(organization.Id))
        {
            var stored = await db.Jobs.Include(j => j.Lines).SingleAsync(j => j.Id == job.Id);
            if (close == "complete")
            {
                foreach (var line in stored.Lines)
                {
                    line.Collect(line.Amount, Today, null, user.Id, Now, Today, WonDate);
                }

                await db.SaveChangesAsync();
                stored.Complete(stored.Lines, user.Id, Today, Now);
            }
            else
            {
                stored.Cancel($"Gerekçe {name}", user.Id, Today, Now);
            }

            await db.SaveChangesAsync();
        }

        return (organization.Id, job.Id);
    }

    private ScorecardDbContext CreateContext(Guid? organizationId)
    {
        var options = new DbContextOptionsBuilder<ScorecardDbContext>()
            .UseNpgsql(_database.GetConnectionString())
            .UseSnakeCaseNamingConvention()
            .Options;
        return new ScorecardDbContext(options, new Tenant(organizationId));
    }

    private static async Task<string?> ScalarAsync(NpgsqlConnection connection, string sql, Guid id)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", id);
        return (string?)await command.ExecuteScalarAsync();
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, Guid id)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", id);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<string> ErrorAsync(NpgsqlConnection connection, string sql, Guid id)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", id);
        var error = await Should.ThrowAsync<PostgresException>(() =>
            command.ExecuteNonQueryAsync()
        );
        return error.SqlState;
    }

    private sealed record Tenant(Guid? OrganizationId) : ITenantContext
    {
        public Guid? UserId => null;
    }
}
