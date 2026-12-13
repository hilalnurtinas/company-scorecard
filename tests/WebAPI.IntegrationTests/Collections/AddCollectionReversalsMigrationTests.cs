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

namespace CompanyScorecard.WebAPI.IntegrationTests.Collections;

/// <summary>
/// Spec 0013 — AC-5 (plan R3): geri alma kaydı salt eklemedir — veritabanı UPDATE ve TRUNCATE'i reddeder;
/// spec 0018 (ADR-0007) ile DELETE de reddedilir, tek istisna kurum silme yolu (<c>OrganizationPurgeTests</c>);
/// kurum FK'si CASCADE kalır. Olay kaydında metin
/// sütunu eklenmez. Kendi PostgreSQL 17 konteyneri: tüm migration'lar uygulanır, kayıtlar domain
/// fabrikalarıyla yazılır.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AddCollectionReversalsMigrationTests : IAsyncLifetime
{
    private const string PreviousMigration = "20261209194833_AddCollections";

    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:17")
        .WithDatabase("scorecard_reversals_migration")
        .WithUsername("scorecard_test")
        .WithPassword(Convert.ToHexString(RandomNumberGenerator.GetBytes(24)))
        .Build();

    public Task InitializeAsync() => _database.StartAsync();

    public Task DisposeAsync() => _database.DisposeAsync().AsTask();

    [Fact]
    public async Task AddCollectionReversals_UpdateRejected()
    {
        await using (var db = CreateContext(null))
        {
            await db.Database.MigrateAsync();
        }

        var (organizationId, reversalId) = await SeedReversalAsync("Silinecek Kurum A.Ş.");
        var (_, otherReversalId) = await SeedReversalAsync("Kalan Kurum A.Ş.");

        await using var connection = new NpgsqlConnection(_database.GetConnectionString());
        await connection.OpenAsync();
        var before = await ReadReversalsAsync(connection);
        before.Keys.Order().ShouldBe(new[] { reversalId, otherReversalId }.Order());
        before[reversalId].ShouldBe(("Gerekçe Silinecek Kurum A.Ş.", "Not", 100m));

        // UPDATE (her sütun) ve TRUNCATE reddedilir; kayıt değişmez.
        foreach (
            var sql in new[]
            {
                "UPDATE collection_reversals SET reason = 'Değişti'",
                "UPDATE collection_reversals SET collected_note = NULL",
                "UPDATE collection_reversals SET amount = 1",
                "TRUNCATE collection_reversals",
                "TRUNCATE collection_reversals CASCADE",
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

        (await ReadReversalsAsync(connection)).ShouldBe(before);

        // Olay kaydına metin sütunu eklenmez: gerekçe ve not yalnız geri alma kaydındadır.
        await using (
            var columns = new NpgsqlCommand(
                """
                SELECT column_name FROM information_schema.columns
                WHERE table_name = 'event_log' AND data_type IN ('text', 'character varying')
                ORDER BY column_name
                """,
                connection
            )
        )
        {
            await using var reader = await columns.ExecuteReaderAsync();
            var names = new List<string>();
            while (await reader.ReadAsync())
            {
                names.Add(reader.GetString(0));
            }

            // from_role / to_role (spec 0024): sabit dört değerli rol, serbest metin değil.
            names.ShouldBe([
                "allocation_template",
                "entity_type",
                "from_role",
                "from_status",
                "job_number",
                "loss_reason",
                "to_role",
                "to_status",
                "type",
            ]);
        }

        // Kurum FK'si CASCADE'dir; DELETE ise spec 0018 (ADR-0007) ile silme yolu dışında reddedilir ve kayıt
        // değişmez. Silme yolu OrganizationPurgeTests'te.
        await using (
            var rule = new NpgsqlCommand(
                """
                SELECT confdeltype::text FROM pg_constraint
                WHERE conname = 'fk_collection_reversals_organizations_organization_id'
                """,
                connection
            )
        )
        {
            ((string)(await rule.ExecuteScalarAsync())!).ShouldBe("c");
        }

        await using (
            var delete = new NpgsqlCommand(
                "DELETE FROM collection_reversals WHERE organization_id = @id",
                connection
            )
        )
        {
            delete.Parameters.AddWithValue("id", organizationId);
            var error = await Should.ThrowAsync<PostgresException>(() =>
                delete.ExecuteNonQueryAsync()
            );
            error.SqlState.ShouldBe("P0001");
        }

        (await ReadReversalsAsync(connection))
            .Keys.Order()
            .ShouldBe(new[] { reversalId, otherReversalId }.Order());
    }

    /// <summary>
    /// 0012 review round 1 F-4 deseni: geri alma kaydı varken <c>Down</c> açık mesajla düşer, hiçbir şeyi
    /// değiştirmez; kayıt yokken çalışır.
    /// </summary>
    [Fact]
    public async Task AddCollectionReversals_Down_GuardedWhenReversalExists()
    {
        await using (var db = CreateContext(null))
        {
            await db.GetService<IMigrator>().MigrateAsync();
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
            (await db.Database.GetAppliedMigrationsAsync()).Last().ShouldBe(PreviousMigration);
            await db.Database.MigrateAsync();
        }

        var (_, reversalId) = await SeedReversalAsync("Geri Alma Göç A.Ş.");

        await using (var db = CreateContext(null))
        {
            var error = await Should.ThrowAsync<PostgresException>(() =>
                db.GetService<IMigrator>().MigrateAsync(PreviousMigration)
            );
            error.SqlState.ShouldBe("P0001");
            error.MessageText.ShouldBe(AddCollectionReversals.DownGuardMessage);
            (await db.Database.GetAppliedMigrationsAsync())
                .Last()
                .ShouldEndWith("_AddCollectionReversals");
        }

        await using var connection = new NpgsqlConnection(_database.GetConnectionString());
        await connection.OpenAsync();
        (await ReadReversalsAsync(connection)).Keys.ShouldBe([reversalId]);
    }

    /// <summary>
    /// Kurum, kullanıcı, müşteri, teklif ve tek seferlik iş (₺100); satır tahsil edilir, ardından geri alınır
    /// (iki ayrı kayıtla, domain fabrikalarıyla, kiracı bağlamında).
    /// </summary>
    private async Task<(Guid OrganizationId, Guid ReversalId)> SeedReversalAsync(string name)
    {
        var organization = Organization.Create(name, Now);
        var user = User.Create(
            organization.Id,
            $"u{Guid.NewGuid():N}@r-test.example",
            "Geri Alan",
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
            new QuoteContent("Konu", new QuoteAmount(100m), new DateOnly(2026, 11, 1), null, null),
            Now
        );
        var job = Job.OpenFromQuote(
            organization.Id,
            new JobNumber(1),
            quote.Id,
            customer.Id,
            100m,
            new DateOnly(2026, 11, 5),
            AllocationTemplate.OneTime,
            null,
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

        await using (var db = CreateContext(organization.Id))
        {
            var line = await db.RevenueLines.SingleAsync(l => l.JobId == job.Id);
            var today = new DateOnly(2026, 12, 10);
            line.Collect(100m, today, "Not", user.Id, Now, today, new DateOnly(2026, 11, 5));
            await db.SaveChangesAsync();
            var reversal = line.ReverseCollection($"Gerekçe {name}", user.Id, Now);
            db.CollectionReversals.Add(reversal);
            await db.SaveChangesAsync();
            return (organization.Id, reversal.Id);
        }
    }

    private ScorecardDbContext CreateContext(Guid? organizationId)
    {
        var options = new DbContextOptionsBuilder<ScorecardDbContext>()
            .UseNpgsql(_database.GetConnectionString())
            .UseSnakeCaseNamingConvention()
            .Options;
        return new ScorecardDbContext(options, new Tenant(organizationId));
    }

    private static async Task<
        Dictionary<Guid, (string Reason, string? Note, decimal Amount)>
    > ReadReversalsAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand(
            "SELECT id, reason, collected_note, amount FROM collection_reversals",
            connection
        );
        await using var reader = await command.ExecuteReaderAsync();
        var result = new Dictionary<Guid, (string, string?, decimal)>();
        while (await reader.ReadAsync())
        {
            result.Add(
                reader.GetGuid(0),
                (
                    reader.GetString(1),
                    reader.IsDBNull(2) ? null : reader.GetString(2),
                    reader.GetDecimal(3)
                )
            );
        }

        return result;
    }

    private sealed record Tenant(Guid? OrganizationId) : ITenantContext
    {
        public Guid? UserId => null;
    }
}
