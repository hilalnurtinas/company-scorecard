using System.Security.Cryptography;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.Persistence.Contexts;
using CompanyScorecard.Persistence.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Testcontainers.PostgreSql;

namespace CompanyScorecard.WebAPI.IntegrationTests.Targets;

/// <summary>
/// Spec 0015 — AC-5 (plan R3, R1, R4): hedef tarihçesi salt eklemedir — veritabanı UPDATE ve TRUNCATE'i
/// reddeder; spec 0018 (ADR-0007) ile DELETE de reddedilir, tek istisna kurum silme yolu
/// (<c>OrganizationPurgeTests</c>); kurum FK'si CASCADE kalır. Hedef tutarı
/// kuruşsuz ve pozitif (CHECK); dönem benzersiz. Olay kaydına metin sütunu eklenmez. Down, tarihçe varken
/// açık mesajla düşer. Kendi PostgreSQL 17 konteyneri; kayıtlar domain fabrikalarıyla yazılır.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AddTargetsMigrationTests : IAsyncLifetime
{
    private const string PreviousMigration = "20261210104422_AddCollectionReversals";

    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:17")
        .WithDatabase("scorecard_targets_migration")
        .WithUsername("scorecard_test")
        .WithPassword(Convert.ToHexString(RandomNumberGenerator.GetBytes(24)))
        .Build();

    public Task InitializeAsync() => _database.StartAsync();

    public Task DisposeAsync() => _database.DisposeAsync().AsTask();

    [Fact]
    public async Task AddTargets_HistoryUpdateRejected()
    {
        await using (var db = CreateContext(null))
        {
            await db.Database.MigrateAsync();
        }

        var (organizationId, changeIds) = await SeedHistoryAsync("Silinecek Hedef A.Ş.");
        var (_, otherChangeIds) = await SeedHistoryAsync("Kalan Hedef A.Ş.");

        await using var connection = new NpgsqlConnection(_database.GetConnectionString());
        await connection.OpenAsync();
        var before = await ReadHistoryAsync(connection);
        before.Count.ShouldBe(4);
        before[changeIds[1]].ShouldBe((450_000m, 400_000m));

        // UPDATE (her sütun) ve TRUNCATE reddedilir; tarihçe değişmez.
        foreach (
            var sql in new[]
            {
                "UPDATE target_changes SET amount = 1",
                "UPDATE target_changes SET previous_amount = NULL",
                "UPDATE target_changes SET past_month_correction = NOT past_month_correction",
                "UPDATE target_changes SET changed_at = now()",
                "TRUNCATE target_changes",
                "TRUNCATE target_changes CASCADE",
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

        (await ReadHistoryAsync(connection)).ShouldBe(before);

        // Hedef tutarı kuruşsuz ve pozitif; dönem kurum içinde benzersiz; sıra kapsama uygun.
        foreach (
            var (sql, constraint) in new[]
            {
                ("UPDATE targets SET amount = 450000.50", "ck_targets_amount_whole_positive"),
                ("UPDATE targets SET amount = 0", "ck_targets_amount_whole_positive"),
                ("UPDATE targets SET amount = -5", "ck_targets_amount_whole_positive"),
                ("UPDATE targets SET \"index\" = 13", "ck_targets_index_range"),
                (
                    "UPDATE targets SET \"index\" = 5 WHERE scope = 'Quarter'",
                    "ck_targets_index_range"
                ),
                (
                    "UPDATE targets SET scope = 'Month', \"index\" = 11",
                    "ux_targets_organization_id_year_scope_index"
                ),
            }
        )
        {
            await using var command = new NpgsqlCommand(sql, connection);
            var error = await Should.ThrowAsync<PostgresException>(() =>
                command.ExecuteNonQueryAsync()
            );
            error.ConstraintName.ShouldBe(constraint, sql);
        }

        // Olay kaydına metin sütunu eklenmez: hedef kapsamı tam sayı, eski değer numeric.
        await using (
            var columns = new NpgsqlCommand(
                """
                SELECT column_name || ':' || data_type FROM information_schema.columns
                WHERE table_name = 'event_log' AND column_name IN ('previous_amount', 'target_scope')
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

            names.ShouldBe(["previous_amount:numeric", "target_scope:integer"]);
        }

        // Kurum FK'si CASCADE'dir; DELETE ise spec 0018 (ADR-0007) ile silme yolu dışında reddedilir ve tarihçe
        // değişmez. Silme yolu OrganizationPurgeTests'te.
        foreach (
            var name in new[]
            {
                "fk_target_changes_organizations_organization_id",
                "fk_targets_organizations_organization_id",
            }
        )
        {
            await using var rule = new NpgsqlCommand(
                "SELECT confdeltype::text FROM pg_constraint WHERE conname = @name",
                connection
            );
            rule.Parameters.AddWithValue("name", name);
            ((string)(await rule.ExecuteScalarAsync())!).ShouldBe("c", name);
        }

        await using (
            var delete = new NpgsqlCommand(
                "DELETE FROM target_changes WHERE organization_id = @id",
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

        (await ReadHistoryAsync(connection))
            .Keys.Order()
            .ShouldBe(changeIds.Concat(otherChangeIds).Order());
    }

    /// <summary>0012 review round 1 F-4 deseni: tarihçe varken <c>Down</c> açık mesajla düşer, hiçbir şeyi değiştirmez.</summary>
    [Fact]
    public async Task AddTargets_Down_GuardedWhenHistoryExists()
    {
        await using (var db = CreateContext(null))
        {
            await db.GetService<IMigrator>().MigrateAsync();
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
            (await db.Database.GetAppliedMigrationsAsync()).Last().ShouldBe(PreviousMigration);
            await db.Database.MigrateAsync();
        }

        var (_, changeIds) = await SeedHistoryAsync("Hedef Göç A.Ş.");

        await using (var db = CreateContext(null))
        {
            var error = await Should.ThrowAsync<PostgresException>(() =>
                db.GetService<IMigrator>().MigrateAsync(PreviousMigration)
            );
            error.SqlState.ShouldBe("P0001");
            error.MessageText.ShouldBe(AddTargets.DownGuardMessage);
            (await db.Database.GetAppliedMigrationsAsync()).Last().ShouldEndWith("_AddTargets");
        }

        await using var connection = new NpgsqlConnection(_database.GetConnectionString());
        await connection.OpenAsync();
        (await ReadHistoryAsync(connection)).Keys.Order().ShouldBe(changeIds.Order());
    }

    /// <summary>Kurum, Sahip, Kasım hedefi (konuldu, Aralık'ta değişti) ve 4. çeyrek elle hedefi; olaylarıyla.</summary>
    private async Task<(Guid OrganizationId, Guid[] ChangeIds)> SeedHistoryAsync(string name)
    {
        var organization = Organization.Create(name, Now);
        var user = User.Create(
            organization.Id,
            $"u{Guid.NewGuid():N}@t-test.example",
            "Hedef Sahibi",
            "not-a-real-hash",
            UserRole.Owner,
            Now
        );
        await using var db = CreateContext(organization.Id);
        db.Organizations.Add(organization);
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var november = Target.New(organization.Id, 2026, TargetScope.Month, 11, Now);
        db.Targets.Add(november);
        var set = november.Set(Amount("450.000"), user.Id, new DateOnly(2026, 11, 1), Now)!;
        db.TargetChanges.Add(set);
        db.EventLog.Add(EventLogEntry.TargetChanged(november, set));
        await db.SaveChangesAsync();

        var changed = november.Set(Amount("400.000"), user.Id, new DateOnly(2026, 12, 10), Now)!;
        db.TargetChanges.Add(changed);
        db.EventLog.Add(EventLogEntry.TargetChanged(november, changed));
        await db.SaveChangesAsync();

        var quarter = Target.New(organization.Id, 2026, TargetScope.Quarter, 4, Now);
        db.Targets.Add(quarter);
        await db.SaveChangesAsync();
        return (organization.Id, [set.Id, changed.Id]);
    }

    private static TargetAmount Amount(string text) =>
        TargetAmount.TryParse(text, out var amount, out _)
            ? amount
            : throw new FormatException(text);

    private ScorecardDbContext CreateContext(Guid? organizationId)
    {
        var options = new DbContextOptionsBuilder<ScorecardDbContext>()
            .UseNpgsql(_database.GetConnectionString())
            .UseSnakeCaseNamingConvention()
            .Options;
        return new ScorecardDbContext(options, new Tenant(organizationId));
    }

    private static async Task<
        Dictionary<Guid, (decimal? Previous, decimal? Amount)>
    > ReadHistoryAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand(
            "SELECT id, previous_amount, amount FROM target_changes",
            connection
        );
        await using var reader = await command.ExecuteReaderAsync();
        var result = new Dictionary<Guid, (decimal?, decimal?)>();
        while (await reader.ReadAsync())
        {
            result.Add(
                reader.GetGuid(0),
                (
                    reader.IsDBNull(1) ? null : reader.GetDecimal(1),
                    reader.IsDBNull(2) ? null : reader.GetDecimal(2)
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
