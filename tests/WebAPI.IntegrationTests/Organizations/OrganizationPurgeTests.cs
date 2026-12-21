using System.Security.Cryptography;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Customers;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Notifications;
using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.Persistence.Contexts;
using CompanyScorecard.Persistence.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Testcontainers.PostgreSql;

namespace CompanyScorecard.WebAPI.IntegrationTests.Organizations;

/// <summary>
/// Spec 0018 (ADR-0007): kurum silme kapısı. Kurum yalnız <c>purge_organization</c> yoluyla bütün verisiyle
/// silinir; bu yolun dışında salt ekleme kayıtlarında (olay kaydı, teklif sürümü, tahsilat geri alma, hedef
/// tarihçesi, müşteri kararı — spec 0030) silme reddedilir; her silme kurumun dışında salt ekleme bir silme kaydı bırakır. Kapı bir niyet
/// işaretidir, güvenlik sınırı değildir (ADR-0007): uygulama rolü ayarı kendisi de yazabilir — testler bunun
/// aksini iddia etmez. Kendi PostgreSQL 17 konteyneri; kayıtlar domain fabrikalarıyla yazılır.
/// </summary>
[Trait("Category", "Integration")]
public sealed class OrganizationPurgeTests : IAsyncLifetime
{
    private const string PreviousMigration = "20261210130703_AddTargets";

    private const string PurgeSql = "SELECT purge_organization(@id, @key)";

    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);

    private static readonly string[] AppendOnlyTables =
    [
        "event_log",
        "quote_revisions",
        "collection_reversals",
        "target_changes",
        "customer_decisions",
    ];

    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:17")
        .WithDatabase("scorecard_purge")
        .WithUsername("scorecard_test")
        .WithPassword(Convert.ToHexString(RandomNumberGenerator.GetBytes(24)))
        .Build();

    public async Task InitializeAsync()
    {
        await _database.StartAsync();
        await using var db = CreateContext(null);
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => _database.DisposeAsync().AsTask();

    [Fact]
    public async Task Purge_DeletesOrganizationAndAllItsData_OtherOrganizationUnchanged()
    {
        var purged = await SeedChainAsync("Silinecek Zincir A.Ş.");
        var kept = await SeedChainAsync("Kalan Zincir A.Ş.");
        await using var connection = await OpenAsync();
        var keptBefore = await CountRowsAsync(connection, kept);
        (await CountRowsAsync(connection, purged)).Values.Sum().ShouldBeGreaterThan(0);
        foreach (var table in AppendOnlyTables)
        {
            (await CountRowsAsync(connection, purged))[table].ShouldBeGreaterThan(0, table);
        }

        await PurgeAsync(connection, purged, "KVKK-2026-001");

        (await CountRowsAsync(connection, purged)).ShouldAllBe(pair => pair.Value == 0);
        (await CountRowsAsync(connection, kept)).ShouldBe(keptBefore);
    }

    [Fact]
    public async Task Purge_WithClosedJobs_DeletesEverything_OtherOrganizationUnchanged()
    {
        // Spec 0031 (review round 1 F-4): kapalı işler (TAMAMLANDI ve İPTAL), kapatan kullanıcı
        // (`fk_jobs_users_closed_by`, NO ACTION) ve iş olayları; tetikleyiciler UPDATE'i reddeder, silme yalnız DELETE.
        var purged = await SeedChainWithClosedJobsAsync("Kapalı İşli Silinen A.Ş.");
        var kept = await SeedChainWithClosedJobsAsync("Kapalı İşli Kalan A.Ş.");
        await using var connection = await OpenAsync();
        (await ClosedJobStatusesAsync(connection, purged)).ShouldBe(["Cancelled", "Completed"]);
        var keptBefore = await CountRowsAsync(connection, kept);

        await PurgeAsync(connection, purged, "KVKK-2026-031");

        (await CountRowsAsync(connection, purged)).ShouldAllBe(pair => pair.Value == 0);
        (await CountRowsAsync(connection, kept)).ShouldBe(keptBefore);
        (await ClosedJobStatusesAsync(connection, kept)).ShouldBe(["Cancelled", "Completed"]);
    }

    [Fact]
    public async Task Purge_DeletesWeeklySummaryPreferencesAndDispatches_OtherOrganizationUnchanged()
    {
        // Spec 0038 (plan R9, ADR-0007): haftalık özet tercihi ve gönderim kaydı kurum silme yoluna girer.
        var purged = await SeedWeeklySummaryAsync("Özetli Silinen A.Ş.");
        var kept = await SeedWeeklySummaryAsync("Özetli Kalan A.Ş.");
        await using var connection = await OpenAsync();
        var purgedBefore = await CountRowsAsync(connection, purged);
        purgedBefore["weekly_summary_preferences"].ShouldBe(1);
        purgedBefore["weekly_summary_dispatches"].ShouldBe(1);
        var keptBefore = await CountRowsAsync(connection, kept);

        await PurgeAsync(connection, purged, "KVKK-2026-038");

        (await CountRowsAsync(connection, purged)).ShouldAllBe(pair => pair.Value == 0);
        (await CountRowsAsync(connection, kept)).ShouldBe(keptBefore);
    }

    [Fact]
    public async Task Purge_DeletesRefreshSessions_OtherOrganizationUnchanged()
    {
        // Spec 0039 Req 9 (AC-10, ADR-0007): oturum zincirleri kurum silme yoluna girer (FK CASCADE).
        var purged = await SeedRefreshSessionsAsync("Oturumlu Silinen A.Ş.");
        var kept = await SeedRefreshSessionsAsync("Oturumlu Kalan A.Ş.");
        await using var connection = await OpenAsync();
        (await CountRowsAsync(connection, purged))["refresh_sessions"].ShouldBe(2);
        var keptBefore = await CountRowsAsync(connection, kept);
        keptBefore["refresh_sessions"].ShouldBe(2);

        await PurgeAsync(connection, purged, "KVKK-2026-039");

        (await CountRowsAsync(connection, purged)).ShouldAllBe(pair => pair.Value == 0);
        (await CountRowsAsync(connection, kept)).ShouldBe(keptBefore);
    }

    [Fact]
    public async Task Delete_OutsidePurge_RejectedOnEveryAppendOnlyTable()
    {
        var organizationId = await SeedChainAsync("Silme Denemesi A.Ş.");
        await using var connection = await OpenAsync();
        var before = await CountRowsAsync(connection, organizationId);

        foreach (var table in AppendOnlyTables)
        {
            var error = await Should.ThrowAsync<PostgresException>(
                () =>
                    ExecuteAsync(
                        connection,
                        $"DELETE FROM {table} WHERE organization_id = @id",
                        ("id", organizationId)
                    ),
                table
            );
            error.SqlState.ShouldBe("P0001", table);
        }

        (await CountRowsAsync(connection, organizationId)).ShouldBe(before);
    }

    [Fact]
    public async Task DeleteOrganization_Directly_WithAppendOnlyRows_Rejected()
    {
        var organizationId = await SeedChainAsync("Doğrudan Silme A.Ş.");
        await using var connection = await OpenAsync();
        var before = await CountRowsAsync(connection, organizationId);

        var error = await Should.ThrowAsync<PostgresException>(() =>
            ExecuteAsync(
                connection,
                "DELETE FROM organizations WHERE id = @id",
                ("id", organizationId)
            )
        );

        error.SqlState.ShouldBe("P0001");
        (await CountRowsAsync(connection, organizationId)).ShouldBe(before);
    }

    [Fact]
    public async Task DeleteOrganization_Directly_WithoutAppendOnlyRows_Allowed()
    {
        var organization = Organization.Create("Kaydı Olmayan A.Ş.", Now);
        await using (var db = CreateContext(organization.Id))
        {
            db.Organizations.Add(organization);
            db.Users.Add(NewUser(organization.Id));
            await db.SaveChangesAsync();
        }

        await using var connection = await OpenAsync();
        (
            await ExecuteAsync(
                connection,
                "DELETE FROM organizations WHERE id = @id",
                ("id", organization.Id)
            )
        ).ShouldBe(1);
        (await CountRowsAsync(connection, organization.Id)).ShouldAllBe(pair => pair.Value == 0);
    }

    [Fact]
    public async Task Purge_OtherOrganizationsAppendOnlyRow_RejectedAndRolledBack()
    {
        var purged = await SeedChainAsync("Silinen Kurum A.Ş.");
        var other = await SeedChainAsync("Komşu Kurum A.Ş.");
        await using var connection = await OpenAsync();
        var purgedBefore = await CountRowsAsync(connection, purged);
        var otherBefore = await CountRowsAsync(connection, other);

        // A'nın kapısı açıkken B'nin salt ekleme satırı silinemez.
        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await ExecuteAsync(
                connection,
                "SELECT set_config('scorecard.purge_org', @id, true)",
                ("id", purged.ToString())
            );
            foreach (var table in AppendOnlyTables)
            {
                await ExecuteAsync(connection, "SAVEPOINT attempt");
                var error = await Should.ThrowAsync<PostgresException>(
                    () =>
                        ExecuteAsync(
                            connection,
                            $"DELETE FROM {table} WHERE organization_id = @id",
                            ("id", other)
                        ),
                    table
                );
                error.SqlState.ShouldBe("P0001", table);
                await ExecuteAsync(connection, "ROLLBACK TO SAVEPOINT attempt");
            }

            await transaction.RollbackAsync();
        }

        // Silme yolunun ardından aynı işlemde B'ye dokunma girişimi işlemin tamamını geri aldırır.
        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await PurgeAsync(connection, purged, "KVKK-2026-002");
            await Should.ThrowAsync<PostgresException>(() =>
                ExecuteAsync(
                    connection,
                    "DELETE FROM event_log WHERE organization_id = @id",
                    ("id", other)
                )
            );
            await transaction.RollbackAsync();
        }

        (await CountRowsAsync(connection, purged)).ShouldBe(purgedBefore);
        (await CountRowsAsync(connection, other)).ShouldBe(otherBefore);
        (await PurgeRecordsAsync(connection, purged)).ShouldBeEmpty();
    }

    /// <summary>
    /// CB-4 ve plan R3: kapı yalnız silme yolunun kendi çalışması süresince açıktır. Açık kalan kapı davranışta
    /// zor görünür (silinen kurumun satırı kalmaz, rollback ayarı geri alır), bu yüzden kapının değeri de
    /// doğrudan doğrulanır: silme yolundan sonra aynı işlemde, commit'ten sonra ve rollback'ten sonra boştur
    /// (VERIFY round 1 L-1).
    /// </summary>
    [Fact]
    public async Task Delete_AfterPurgeTransaction_RejectedAgain()
    {
        var committed = await SeedChainAsync("Tamamlanan Silme A.Ş.");
        var rolledBack = await SeedChainAsync("Geri Alınan Silme A.Ş.");
        var witness = await SeedChainAsync("Tanık Kurum A.Ş.");
        await using var connection = await OpenAsync();
        var rolledBackBefore = await CountRowsAsync(connection, rolledBack);

        // Tamamlanan işlemden sonra aynı oturumda kapı kapalıdır.
        await PurgeAsync(connection, committed, "KVKK-2026-003");
        (await GateValueAsync(connection)).ShouldBe("", "commit'ten sonra");
        await ShouldRejectDeleteAsync(connection, witness);

        // Geri alınan işlemden sonra da kapalıdır; kurum yerindedir.
        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await PurgeAsync(connection, rolledBack, "KVKK-2026-004");
            await transaction.RollbackAsync();
        }

        (await GateValueAsync(connection)).ShouldBe("", "rollback'ten sonra");
        (await CountRowsAsync(connection, rolledBack)).ShouldBe(rolledBackBefore);
        await ShouldRejectDeleteAsync(connection, rolledBack);

        // Kapı silme yolu bitince kapanır: aynı işlemde, silme yolundan hemen sonra da kapalıdır (plan R3).
        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await PurgeAsync(connection, rolledBack, "KVKK-2026-005");
            (await GateValueAsync(connection)).ShouldBe("", "aynı işlemde silme yolundan sonra");
            await ShouldRejectDeleteAsync(connection, witness);
            await transaction.RollbackAsync();
        }
    }

    [Fact]
    public async Task Purge_WritesPurgeRecord_WithoutPersonalData()
    {
        var organizationId = await SeedChainAsync("Kayıtlı Silme A.Ş.");
        await using var connection = await OpenAsync();

        await PurgeAsync(connection, organizationId, "KVKK-2026-006");

        var record = (await PurgeRecordsAsync(connection, organizationId)).ShouldHaveSingleItem();
        record.RequestKey.ShouldBe("KVKK-2026-006");
        record.PurgedAt.Offset.ShouldBe(TimeSpan.Zero);
        (DateTimeOffset.UtcNow - record.PurgedAt)
            .Duration()
            .ShouldBeLessThan(TimeSpan.FromMinutes(5));

        // Kayıtta yalnız kimlik, zaman ve istek anahtarı vardır: ad, e-posta, iletişim sütunu yok.
        await using (
            var columns = new NpgsqlCommand(
                """
                SELECT string_agg(column_name, ',' ORDER BY column_name)
                FROM information_schema.columns WHERE table_name = 'organization_purges'
                """,
                connection
            )
        )
        {
            ((string)(await columns.ExecuteScalarAsync())!).ShouldBe(
                "id,organization_id,purged_at,request_key"
            );
        }

        // İstek anahtarı bilet/talep biçimidir (plan R2): boşluk ve `@` geçemez, böylece e-posta ve serbest
        // metin yazılamaz; ad biçimli bir anahtar (ör. AyseDemir) teknik olarak engellenemez.
        foreach (var key in new[] { "Ayşe Demir", "ayse.demir@boreas.example" })
        {
            var other = await SeedChainAsync($"Anahtar Denemesi {key.Length} A.Ş.");
            var error = await Should.ThrowAsync<PostgresException>(
                () => PurgeAsync(connection, other, key),
                key
            );
            error.SqlState.ShouldBe("P0001", key);
            (await PurgeRecordsAsync(connection, other)).ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task Purge_BlankRequestKey_RejectedNothingDeleted()
    {
        var organizationId = await SeedChainAsync("Boş Anahtar A.Ş.");
        await using var connection = await OpenAsync();
        var before = await CountRowsAsync(connection, organizationId);

        foreach (var key in new[] { "", "   " })
        {
            var error = await Should.ThrowAsync<PostgresException>(
                () => PurgeAsync(connection, organizationId, key),
                $"'{key}'"
            );
            error.SqlState.ShouldBe("P0001");
        }

        (await CountRowsAsync(connection, organizationId)).ShouldBe(before);
        (await PurgeRecordsAsync(connection, organizationId)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Purge_RolledBack_NoPurgeRecord()
    {
        var organizationId = await SeedChainAsync("Vazgeçilen Silme A.Ş.");
        await using var connection = await OpenAsync();
        var before = await CountRowsAsync(connection, organizationId);

        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await PurgeAsync(connection, organizationId, "KVKK-2026-007");
            (await PurgeRecordsAsync(connection, organizationId)).ShouldHaveSingleItem();
            await transaction.RollbackAsync();
        }

        (await PurgeRecordsAsync(connection, organizationId)).ShouldBeEmpty();
        (await CountRowsAsync(connection, organizationId)).ShouldBe(before);
    }

    /// <summary>
    /// Tablo kısıtı fonksiyondan bağımsızdır: uygulama rolü silme kaydına doğrudan da yazabilir (ADR-0007, kapı
    /// bir güvenlik sınırı değildir); kişisel veri biçimli anahtar orada da reddedilir (review round 1 L-2).
    /// </summary>
    [Fact]
    public async Task PurgeRecord_DirectInsertWithPersonalKey_RejectedByCheck()
    {
        await using var connection = await OpenAsync();
        var organizationId = Guid.NewGuid();

        foreach (var key in new[] { "Ayşe Demir", "ayse.demir@boreas.example", "", "   " })
        {
            var error = await Should.ThrowAsync<PostgresException>(
                () =>
                    ExecuteAsync(
                        connection,
                        "INSERT INTO organization_purges (organization_id, request_key) VALUES (@id, @key)",
                        ("id", organizationId),
                        ("key", key)
                    ),
                $"'{key}'"
            );
            error.SqlState.ShouldBe("23514", key);
            error.ConstraintName.ShouldBe("ck_organization_purges_request_key", key);
        }

        (await PurgeRecordsAsync(connection, organizationId)).ShouldBeEmpty();
    }

    /// <summary>
    /// Aynı kurum için eşzamanlı iki silmeden yalnız biri kayıt bırakır: ikincisi birincinin işlemini bekler,
    /// birinci tamamlanınca kurum yoktur ve açık hatayla düşer (CB-7; review round 1 M-1).
    /// </summary>
    [Fact]
    public async Task Purge_ConcurrentSameOrganization_SecondRejectedSingleRecord()
    {
        var organizationId = await SeedChainAsync("Eşzamanlı Silme A.Ş.");
        await using var first = await OpenAsync();
        await using var second = await OpenAsync();
        await using var observer = await OpenAsync();

        await using var transaction = await first.BeginTransactionAsync();
        await PurgeAsync(first, organizationId, "KVKK-2026-012");

        var secondPid = await ScalarAsync<int>(second, "SELECT pg_backend_pid()");
        var secondPurge = PurgeAsync(second, organizationId, "KVKK-2026-013");

        // İkinci oturum birincinin satır kilidinde bekleyene kadar (en çok 10 sn) gözle.
        var waited = false;
        for (var attempt = 0; attempt < 100 && !waited; attempt++)
        {
            waited = await ScalarAsync<bool>(
                observer,
                "SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE pid = @pid AND wait_event_type = 'Lock')",
                ("pid", secondPid)
            );
            if (!waited)
            {
                await Task.Delay(100);
            }
        }

        waited.ShouldBeTrue("ikinci silme birincinin kilidinde beklemeli");
        await transaction.CommitAsync();

        var error = await Should.ThrowAsync<PostgresException>(() => secondPurge);
        error.SqlState.ShouldBe("P0001");
        (await PurgeRecordsAsync(observer, organizationId))
            .Select(record => record.RequestKey)
            .ShouldBe(["KVKK-2026-012"]);
    }

    [Fact]
    public async Task PurgeRecord_UpdateDeleteTruncate_Rejected()
    {
        var organizationId = await SeedChainAsync("Silme Kaydı Koruması A.Ş.");
        await using var connection = await OpenAsync();
        await PurgeAsync(connection, organizationId, "KVKK-2026-008");

        foreach (
            var sql in new[]
            {
                "UPDATE organization_purges SET request_key = 'DEGISTI' WHERE organization_id = @id",
                "UPDATE organization_purges SET purged_at = purged_at - interval '1 day' WHERE organization_id = @id",
                "DELETE FROM organization_purges WHERE organization_id = @id",
                "TRUNCATE organization_purges",
            }
        )
        {
            // Dışarıda da, silinen kurumun kapısı açıkken de reddedilir.
            foreach (var withGate in new[] { false, true })
            {
                await using var transaction = await connection.BeginTransactionAsync();
                if (withGate)
                {
                    await ExecuteAsync(
                        connection,
                        "SELECT set_config('scorecard.purge_org', @id, true)",
                        ("id", organizationId.ToString())
                    );
                }

                var error = await Should.ThrowAsync<PostgresException>(
                    () => ExecuteAsync(connection, sql, ("id", organizationId)),
                    $"{sql} (kapı: {withGate})"
                );
                error.SqlState.ShouldBe("P0001", sql);
                await transaction.RollbackAsync();
            }
        }

        var record = (await PurgeRecordsAsync(connection, organizationId)).ShouldHaveSingleItem();
        record.RequestKey.ShouldBe("KVKK-2026-008");
    }

    [Fact]
    public async Task Purge_UnknownOrAlreadyPurgedOrganization_RejectedNoRecord()
    {
        var organizationId = await SeedChainAsync("İki Kez Silinen A.Ş.");
        var witness = await SeedChainAsync("Tanık İki A.Ş.");
        await using var connection = await OpenAsync();
        var witnessBefore = await CountRowsAsync(connection, witness);
        await PurgeAsync(connection, organizationId, "KVKK-2026-009");

        foreach (var id in new[] { organizationId, Guid.NewGuid() })
        {
            var error = await Should.ThrowAsync<PostgresException>(() =>
                PurgeAsync(connection, id, "KVKK-2026-010")
            );
            error.SqlState.ShouldBe("P0001");
        }

        (await PurgeRecordsAsync(connection, organizationId))
            .Select(record => record.RequestKey)
            .ShouldBe(["KVKK-2026-009"]);
        (await CountRowsAsync(connection, witness)).ShouldBe(witnessBefore);
    }

    [Fact]
    public async Task UpdateAndTruncate_RejectedInsideAndOutsidePurge()
    {
        var organizationId = await SeedChainAsync("Güncelleme Denemesi A.Ş.");
        await using var connection = await OpenAsync();

        foreach (var withGate in new[] { false, true })
        {
            foreach (
                var sql in new[]
                {
                    "UPDATE event_log SET occurred_at = occurred_at WHERE organization_id = @id",
                    "UPDATE collection_reversals SET reason = 'Değişti' WHERE organization_id = @id",
                    "UPDATE target_changes SET amount = amount WHERE organization_id = @id",
                    "UPDATE customer_decisions SET name = 'Değişti' WHERE organization_id = @id",
                    "TRUNCATE event_log CASCADE",
                    "TRUNCATE customer_decisions",
                    "TRUNCATE quote_revisions CASCADE",
                    "TRUNCATE collection_reversals",
                    "TRUNCATE target_changes",
                }
            )
            {
                await using var transaction = await connection.BeginTransactionAsync();
                if (withGate)
                {
                    await ExecuteAsync(
                        connection,
                        "SELECT set_config('scorecard.purge_org', @id, true)",
                        ("id", organizationId.ToString())
                    );
                }

                var error = await Should.ThrowAsync<PostgresException>(
                    () => ExecuteAsync(connection, sql, ("id", organizationId)),
                    $"{sql} (kapı: {withGate})"
                );
                error.SqlState.ShouldBe("P0001", sql);
                await transaction.RollbackAsync();
            }
        }

        // Taslak sürüm gönderilene kadar düzenlenebilir (spec 0006); gönderilmiş sürüm düzenlenemez (0008).
        (
            await ExecuteAsync(
                connection,
                "UPDATE quote_revisions SET note = 'Taslak notu' WHERE organization_id = @id AND sent_date IS NULL",
                ("id", organizationId)
            )
        ).ShouldBe(1);
        await ExecuteAsync(
            connection,
            "UPDATE quote_revisions SET sent_date = DATE '2026-12-10' WHERE organization_id = @id AND sent_date IS NULL",
            ("id", organizationId)
        );
        var sent = await Should.ThrowAsync<PostgresException>(() =>
            ExecuteAsync(
                connection,
                "UPDATE quote_revisions SET note = 'Gönderilmiş' WHERE organization_id = @id",
                ("id", organizationId)
            )
        );
        sent.SqlState.ShouldBe("P0001");
    }

    /// <summary>
    /// 0012 review round 1 F-4 deseni: silme kaydı varken <c>Down</c> açık mesajla düşer ve hiçbir şeyi
    /// değiştirmez; kayıt yokken çalışır ve 0013/0015'in kapısız tetikleyicilerine döner.
    /// </summary>
    [Fact]
    public async Task Down_GuardedWhenPurgeRecordExists()
    {
        var organizationId = await SeedChainAsync("Göç Silme A.Ş.");
        await using (var connection = await OpenAsync())
        {
            await PurgeAsync(connection, organizationId, "KVKK-2026-011");
        }

        await using (var db = CreateContext(null))
        {
            var error = await Should.ThrowAsync<PostgresException>(() =>
                db.GetService<IMigrator>().MigrateAsync(PreviousMigration)
            );
            error.SqlState.ShouldBe("P0001");
            error.MessageText.ShouldBe(AddOrganizationPurge.DownGuardMessage);
            (await db.Database.GetAppliedMigrationsAsync())
                .Last()
                .ShouldEndWith("_AddOrganizationPurge");
        }

        await using (var connection = await OpenAsync())
        {
            (await PurgeRecordsAsync(connection, organizationId)).ShouldHaveSingleItem();
        }
    }

    /// <summary>Spec 0030: müşteri kararı olayı varken <c>AddCustomerDecisions</c> geri alınamaz, hiçbir şey değişmez.</summary>
    [Fact]
    public async Task Down_GuardedWhenCustomerDecisionsExist()
    {
        var organizationId = await SeedChainAsync("Göç Karar A.Ş.");
        await using var db = CreateContext(null);
        var error = await Should.ThrowAsync<PostgresException>(() =>
            db.GetService<IMigrator>().MigrateAsync("20261213160511_AddQuoteShareLinks")
        );

        error.MessageText.ShouldBe(AddCustomerDecisions.DownGuardMessage);
        (await db.Database.GetAppliedMigrationsAsync())
            .Last()
            .ShouldEndWith("_AddCustomerDecisions");
        await using var connection = await OpenAsync();
        (await CountRowsAsync(connection, organizationId))["customer_decisions"].ShouldBe(1);
    }

    [Fact]
    public async Task Down_WithoutPurgeRecord_RestoresPreviousTriggers()
    {
        // Müşteri kararı olayı varken AddCustomerDecisions geri alınamaz (Down_GuardedWhenCustomerDecisionsExist).
        var organizationId = await SeedChainAsync("Göç Geri A.Ş.", withCustomerDecision: false);
        await using (var db = CreateContext(null))
        {
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration);
            (await db.Database.GetAppliedMigrationsAsync()).Last().ShouldBe(PreviousMigration);
        }

        await using (var connection = await OpenAsync())
        {
            // 0015'in kapısız hâli: hedef tarihçesinde DELETE yine açık, olay kaydında yine kapalı.
            (
                await ExecuteAsync(
                    connection,
                    "DELETE FROM target_changes WHERE organization_id = @id",
                    ("id", organizationId)
                )
            ).ShouldBeGreaterThan(0);
            (
                await Should.ThrowAsync<PostgresException>(() =>
                    ExecuteAsync(
                        connection,
                        "DELETE FROM event_log WHERE organization_id = @id",
                        ("id", organizationId)
                    )
                )
            ).SqlState.ShouldBe("P0001");
            await using var function = new NpgsqlCommand(
                "SELECT count(*) FROM pg_proc WHERE proname = 'purge_organization'",
                connection
            );
            ((long)(await function.ExecuteScalarAsync())!).ShouldBe(0);
        }

        await using (var db = CreateContext(null))
        {
            await db.Database.MigrateAsync();
        }
    }

    private static async Task ShouldRejectDeleteAsync(
        NpgsqlConnection connection,
        Guid organizationId
    )
    {
        var error = await Should.ThrowAsync<PostgresException>(() =>
            ExecuteAsync(
                connection,
                "DELETE FROM event_log WHERE organization_id = @id",
                ("id", organizationId)
            )
        );
        error.SqlState.ShouldBe("P0001");
    }

    /// <summary>
    /// Kurum, kullanıcı, müşteri, teklif (R0 sürümü ve oluşturma olayı), tek seferlik iş; satır tahsil edilip
    /// geri alınır; bir ay hedefi konur (tarihçe ve olay); gönderilmiş ikinci teklife müşteri kararı verilir (spec 0030).
    /// Bütün salt ekleme tablolarında satır olur.
    /// </summary>
    private async Task<Guid> SeedChainAsync(string name, bool withCustomerDecision = true)
    {
        var organization = Organization.Create(name, Now);
        var user = NewUser(organization.Id);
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
            db.EventLog.Add(EventLogEntry.QuoteCreated(quote, user.Id, Now));
            db.Jobs.Add(job);
            await db.SaveChangesAsync();
        }

        await using (var db = CreateContext(organization.Id))
        {
            var line = await db.RevenueLines.SingleAsync(l => l.JobId == job.Id);
            var today = new DateOnly(2026, 12, 11);
            line.Collect(100m, today, "Not", user.Id, Now, today, new DateOnly(2026, 11, 5));
            await db.SaveChangesAsync();
            db.CollectionReversals.Add(line.ReverseCollection($"Gerekçe {name}", user.Id, Now));
            await db.SaveChangesAsync();

            var target = Target.New(organization.Id, 2026, TargetScope.Month, 12, Now);
            db.Targets.Add(target);
            var change = target.Set(new TargetAmount(300_000m), user.Id, today, Now)!;
            db.TargetChanges.Add(change);
            db.EventLog.Add(EventLogEntry.TargetChanged(target, change));
            await db.SaveChangesAsync();
        }

        // Spec 0030: gönderilmiş ikinci teklif, müşteri bağlantısı ve müşteri kararı (kullanıcısız olayıyla).
        if (!withCustomerDecision)
        {
            return organization.Id;
        }

        var sent = Quote.Create(
            organization.Id,
            new QuoteNumber(2026, 2),
            customer.Id,
            user.Id,
            new QuoteContent(
                "Onaylanan",
                new QuoteAmount(50m),
                new DateOnly(2026, 12, 1),
                null,
                null
            ),
            Now
        );
        sent.Send(new DateOnly(2026, 12, 2), Now);
        var (link, _) = QuoteShareLink.Create(organization.Id, sent.Id, 0, user.Id, Now);
        await using (var db = CreateContext(organization.Id))
        {
            db.Quotes.Add(sent);
            db.QuoteShareLinks.Add(link);
            await db.SaveChangesAsync();
            var decision = CustomerDecision.Create(
                organization.Id,
                sent.Id,
                0,
                link.Id,
                CustomerDecisionKind.Rejected,
                $"Karar Veren {name}",
                "Gerekçe",
                Now
            );
            db.CustomerDecisions.Add(decision);
            db.EventLog.Add(EventLogEntry.CustomerDecided(decision));
            await db.SaveChangesAsync();
        }

        return organization.Id;
    }

    /// <summary><see cref="SeedChainAsync"/> zinciri + Sahip'in haftalık özet tercihi ve bir gönderim kaydı (spec 0038).</summary>
    private async Task<Guid> SeedWeeklySummaryAsync(string name)
    {
        var organizationId = await SeedChainAsync(name);
        await using var db = CreateContext(organizationId);
        var userId = await db.Users.Select(u => u.Id).FirstAsync();
        db.WeeklySummaryPreferences.Add(
            WeeklySummaryPreference.Create(organizationId, userId, true, Now)
        );
        var dispatch = WeeklySummaryDispatch.Start(
            organizationId,
            new SummaryWeek(new DateOnly(2026, 12, 7)),
            userId,
            Now
        );
        dispatch.MarkSent(Now);
        db.WeeklySummaryDispatches.Add(dispatch);
        await db.SaveChangesAsync();
        return organizationId;
    }

    /// <summary><see cref="SeedChainAsync"/> zinciri + kullanıcının biri iptal edilmiş iki oturum zinciri (spec 0039).</summary>
    private async Task<Guid> SeedRefreshSessionsAsync(string name)
    {
        var organizationId = await SeedChainAsync(name);
        await using var db = CreateContext(organizationId);
        var userId = await db.Users.Select(u => u.Id).FirstAsync();
        var open = RefreshSession.Start(organizationId, userId, 1, new string('a', 64), Now);
        open.Use(new string('a', 64), RandomHash(), Now.AddMinutes(14));
        var revoked = RefreshSession.Start(organizationId, userId, 1, RandomHash(), Now);
        revoked.Revoke(Now.AddMinutes(1));
        db.RefreshSessions.AddRange(open, revoked);
        await db.SaveChangesAsync();
        return organizationId;
    }

    private static string RandomHash() =>
        Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    /// <summary>
    /// <see cref="SeedChainAsync"/> zinciri + kapalı işler (spec 0031): geri alınmış satırlı ilk iş İPTAL, tahsil
    /// edilmiş ikinci iş TAMAMLANDI, ikisinin de olayı. Ortak tohum değişmez (Down ve UPDATE testleri ona dayanır).
    /// </summary>
    private async Task<Guid> SeedChainWithClosedJobsAsync(string name)
    {
        var organizationId = await SeedChainAsync(name);
        Guid cancelledJobId;
        Guid customerId;
        Guid userId;
        await using (var db = CreateContext(organizationId))
        {
            var first = await db.Jobs.SingleAsync();
            (cancelledJobId, customerId) = (first.Id, first.CustomerId);
            userId = (await db.Users.SingleAsync()).Id;
        }

        await SeedClosedJobsAsync(organizationId, cancelledJobId, customerId, userId);
        return organizationId;
    }

    private async Task SeedClosedJobsAsync(
        Guid organizationId,
        Guid cancelledJobId,
        Guid customerId,
        Guid userId
    )
    {
        var today = new DateOnly(2026, 12, 11);
        var secondQuote = Quote.Create(
            organizationId,
            new QuoteNumber(2026, 3),
            customerId,
            userId,
            new QuoteContent(
                "Tamamlanan",
                new QuoteAmount(40m),
                new DateOnly(2026, 11, 1),
                null,
                null
            ),
            Now
        );
        var completed = Job.OpenFromQuote(
            organizationId,
            new JobNumber(2),
            secondQuote.Id,
            customerId,
            40m,
            new DateOnly(2026, 11, 5),
            AllocationTemplate.OneTime,
            null,
            new Period(2026, 11),
            Now
        );
        await using (var db = CreateContext(organizationId))
        {
            db.Quotes.Add(secondQuote);
            db.Jobs.Add(completed);
            await db.SaveChangesAsync();
        }

        await using (var db = CreateContext(organizationId))
        {
            var line = await db.RevenueLines.SingleAsync(l => l.JobId == completed.Id);
            line.Collect(40m, today, null, userId, Now, today, new DateOnly(2026, 11, 5));
            await db.SaveChangesAsync();

            var job = await db.Jobs.SingleAsync(j => j.Id == completed.Id);
            var lines = await db.RevenueLines.Where(l => l.JobId == job.Id).ToListAsync();
            job.Complete(lines, userId, today, Now);
            db.EventLog.Add(EventLogEntry.JobTransitioned(job, lines));
            await db.SaveChangesAsync();
        }

        await using (var db = CreateContext(organizationId))
        {
            var job = await db.Jobs.SingleAsync(j => j.Id == cancelledJobId);
            var lines = await db.RevenueLines.Where(l => l.JobId == job.Id).ToListAsync();
            job.Cancel("İptal gerekçesi", userId, today, Now);
            db.EventLog.Add(EventLogEntry.JobTransitioned(job, lines));
            await db.SaveChangesAsync();
        }
    }

    private static async Task<List<string>> ClosedJobStatusesAsync(
        NpgsqlConnection connection,
        Guid organizationId
    )
    {
        await using var command = new NpgsqlCommand(
            "SELECT status FROM jobs WHERE organization_id = @id AND status <> 'Active' ORDER BY status",
            connection
        );
        command.Parameters.AddWithValue("id", organizationId);
        var statuses = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            statuses.Add(reader.GetString(0));
        }

        return statuses;
    }

    private static User NewUser(Guid organizationId) =>
        User.Create(
            organizationId,
            $"u{Guid.NewGuid():N}@p-test.example",
            "Silme Testi",
            "not-a-real-hash",
            UserRole.Owner,
            Now
        );

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(_database.GetConnectionString());
        await connection.OpenAsync();
        return connection;
    }

    private static Task PurgeAsync(NpgsqlConnection connection, Guid organizationId, string key) =>
        ExecuteAsync(connection, PurgeSql, ("id", organizationId), ("key", key));

    private static async Task<int> ExecuteAsync(
        NpgsqlConnection connection,
        string sql,
        params (string Name, object Value)[] parameters
    )
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (parameterName, value) in parameters)
        {
            command.Parameters.AddWithValue(parameterName, value);
        }

        return await command.ExecuteNonQueryAsync();
    }

    /// <summary>Kapının o anki değeri; hiç ayarlanmamışsa boş.</summary>
    private static Task<string> GateValueAsync(NpgsqlConnection connection) =>
        ScalarAsync<string>(
            connection,
            "SELECT coalesce(current_setting('scorecard.purge_org', true), '')"
        );

    private static async Task<T> ScalarAsync<T>(
        NpgsqlConnection connection,
        string sql,
        params (string Name, object Value)[] parameters
    )
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (parameterName, value) in parameters)
        {
            command.Parameters.AddWithValue(parameterName, value);
        }

        return (T)(await command.ExecuteScalarAsync())!;
    }

    /// <summary>
    /// <c>organization_id</c> sütunu olan her tablodaki (silme kaydı hariç) ve <c>organizations</c>'taki satır
    /// sayısı, tablo adına göre.
    /// </summary>
    private static async Task<Dictionary<string, long>> CountRowsAsync(
        NpgsqlConnection connection,
        Guid organizationId
    )
    {
        var tables = new List<string>();
        await using (
            var list = new NpgsqlCommand(
                """
                SELECT table_name FROM information_schema.columns
                WHERE table_schema = 'public' AND column_name = 'organization_id'
                    AND table_name <> 'organization_purges'
                ORDER BY table_name
                """,
                connection
            )
        )
        await using (var reader = await list.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                tables.Add(reader.GetString(0));
            }
        }

        var counts = new Dictionary<string, long>();
        foreach (var table in tables)
        {
            await using var count = new NpgsqlCommand(
                $"SELECT count(*) FROM {table} WHERE organization_id = @id",
                connection
            );
            count.Parameters.AddWithValue("id", organizationId);
            counts[table] = (long)(await count.ExecuteScalarAsync())!;
        }

        await using var organization = new NpgsqlCommand(
            "SELECT count(*) FROM organizations WHERE id = @id",
            connection
        );
        organization.Parameters.AddWithValue("id", organizationId);
        counts["organizations"] = (long)(await organization.ExecuteScalarAsync())!;
        return counts;
    }

    private static async Task<List<(DateTimeOffset PurgedAt, string RequestKey)>> PurgeRecordsAsync(
        NpgsqlConnection connection,
        Guid organizationId
    )
    {
        await using var command = new NpgsqlCommand(
            "SELECT purged_at, request_key FROM organization_purges WHERE organization_id = @id ORDER BY purged_at",
            connection
        );
        command.Parameters.AddWithValue("id", organizationId);
        await using var reader = await command.ExecuteReaderAsync();
        var records = new List<(DateTimeOffset, string)>();
        while (await reader.ReadAsync())
        {
            records.Add((reader.GetFieldValue<DateTimeOffset>(0), reader.GetString(1)));
        }

        return records;
    }

    private ScorecardDbContext CreateContext(Guid? organizationId)
    {
        var options = new DbContextOptionsBuilder<ScorecardDbContext>()
            .UseNpgsql(_database.GetConnectionString())
            .UseSnakeCaseNamingConvention()
            .Options;
        return new ScorecardDbContext(options, new Tenant(organizationId));
    }

    private sealed record Tenant(Guid? OrganizationId) : ITenantContext
    {
        public Guid? UserId => null;
    }
}
