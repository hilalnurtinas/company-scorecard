using System.Security.Cryptography;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Testcontainers.PostgreSql;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0008 plan R3, A-6 (review round 1, F-1): <c>AddQuoteRevisionChain</c> geri doldurması 0007
/// biçimli mevcut veride. Kendi PostgreSQL 17 konteyneri: önceki migration'a kadar uygulanır, 0007
/// biçimli satırlar eklenir, migration uygulanır. Gönderilmiş tekliflerin R0'ı teklifin gönderim
/// tarihiyle donar, geçerli sürüm R0'dır; geri doldurulmuş R0'ın UPDATE'i tetikleyicide reddedilir.
/// </summary>
[Trait("Category", "Integration")]
public sealed class QuoteRevisionChainMigrationTests : IAsyncLifetime
{
    private const string PreviousMigration = "20261208094302_AddQuoteTransitionsAndEventLog";
    private const string RevisionChainMigration = "20261208131102_AddQuoteRevisionChain";

    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:17")
        .WithDatabase("scorecard_migration_test")
        .WithUsername("scorecard_test")
        .WithPassword(Convert.ToHexString(RandomNumberGenerator.GetBytes(24)))
        .Build();

    public Task InitializeAsync() => _database.StartAsync();

    public Task DisposeAsync() => _database.DisposeAsync().AsTask();

    [Fact]
    public async Task AddQuoteRevisionChain_ExistingQuotes_BackfillsSentR0AndFreezesIt()
    {
        var organizationId = Guid.NewGuid();
        var draft = new LegacyQuote(Guid.NewGuid(), 1, "Draft", null, null, null);
        var sent = new LegacyQuote(
            Guid.NewGuid(),
            2,
            "Sent",
            new DateOnly(2026, 11, 3),
            null,
            null
        );
        var lost = new LegacyQuote(
            Guid.NewGuid(),
            3,
            "Lost",
            new DateOnly(2026, 10, 14),
            new DateOnly(2026, 11, 2),
            "Price"
        );
        var abandoned = new LegacyQuote(
            Guid.NewGuid(),
            4,
            "Abandoned",
            null,
            new DateOnly(2026, 11, 5),
            null
        );
        LegacyQuote[] quotes = [draft, sent, lost, abandoned];

        await using (var db = CreateContext())
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(PreviousMigration);
            await InsertLegacyRowsAsync(db, organizationId, quotes);
            await migrator.MigrateAsync(RevisionChainMigration);
        }

        await using var connection = new NpgsqlConnection(_database.GetConnectionString());
        await connection.OpenAsync();
        var rows = await ReadRowsAsync(connection);

        rows.Count.ShouldBe(quotes.Length);
        foreach (var quote in quotes)
        {
            var row = rows[quote.Id];
            row.CurrentRevisionNo.ShouldBe(0, quote.Status);
            row.RevisionNo.ShouldBe(0, quote.Status);
            row.RevisionSentDate.ShouldBe(quote.SentDate, quote.Status);
            row.RevisionSentDate.ShouldBe(row.QuoteSentDate, quote.Status);
        }

        rows[sent.Id].RevisionSentDate.ShouldBe(new DateOnly(2026, 11, 3));
        rows[lost.Id].RevisionSentDate.ShouldBe(new DateOnly(2026, 10, 14));
        rows[draft.Id].RevisionSentDate.ShouldBeNull();
        rows[abandoned.Id].RevisionSentDate.ShouldBeNull();

        await using var update = new NpgsqlCommand(
            "UPDATE quote_revisions SET amount = 1 WHERE quote_id = @quoteId AND revision_no = 0",
            connection
        );
        update.Parameters.AddWithValue("quoteId", sent.Id);
        var error = await Should.ThrowAsync<PostgresException>(() => update.ExecuteNonQueryAsync());
        error.SqlState.ShouldBe("P0001");
        error.MessageText.ShouldContain("append-only");

        (await ReadRowsAsync(connection)).OrderBy(r => r.Key).ShouldBe(rows.OrderBy(r => r.Key));
    }

    private ScorecardDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ScorecardDbContext>()
            .UseNpgsql(_database.GetConnectionString())
            .UseSnakeCaseNamingConvention()
            .Options;
        return new ScorecardDbContext(options, new NoTenant());
    }

    /// <summary>0007 şemasında (migration'dan önce) teklif ve R0 satırları; önkoşullarıyla.</summary>
    private static async Task InsertLegacyRowsAsync(
        ScorecardDbContext db,
        Guid organizationId,
        IEnumerable<LegacyQuote> quotes
    )
    {
        var userId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO organizations (id, name, created_at)
            VALUES ({organizationId}, 'Göç Testi A.Ş.', {Now});
            INSERT INTO users (id, organization_id, email, full_name, password_hash, role, created_at)
            VALUES ({userId}, {organizationId}, 'goc.testi@m-test.example', 'Göç Testi',
                'not-a-real-hash', 'Owner', {Now});
            INSERT INTO customers (id, organization_id, title, tags, title_key, search_key,
                created_at, updated_at)
            VALUES ({customerId}, {organizationId}, 'Göç Müşterisi', {Array.Empty<string>()}, 'goc musterisi',
                'goc musterisi', {Now}, {Now});
            """
        );

        foreach (var quote in quotes)
        {
            var number = $"T-2026-{quote.Sequence:000}";
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO quotes (id, organization_id, year, sequence, number, status, customer_id,
                    assignee_user_id, search_key, created_at, updated_at, sent_date, closed_date,
                    loss_reason)
                VALUES ({quote.Id}, {organizationId}, 2026, {quote.Sequence}, {number},
                    {quote.Status}, {customerId}, {userId}, {number}, {Now}, {Now},
                    {quote.SentDate}, {quote.ClosedDate}, {quote.LossReason});
                INSERT INTO quote_revisions (id, organization_id, quote_id, revision_no, subject,
                    amount, quote_date, valid_until, note, created_at)
                VALUES ({Guid.NewGuid()}, {organizationId}, {quote.Id}, 0, {"Konu " + number},
                    {1000.50m * quote.Sequence}, {new DateOnly(2026, 10, 1)}, NULL, NULL, {Now});
                """
            );
        }
    }

    private static async Task<Dictionary<Guid, MigratedRow>> ReadRowsAsync(
        NpgsqlConnection connection
    )
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT q.id, q.current_revision_no, q.sent_date, r.revision_no, r.sent_date, r.amount
            FROM quotes AS q
            JOIN quote_revisions AS r ON r.quote_id = q.id
            """,
            connection
        );
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new Dictionary<Guid, MigratedRow>();
        while (await reader.ReadAsync())
        {
            rows.Add(
                reader.GetGuid(0),
                new MigratedRow(
                    reader.GetInt32(1),
                    reader.IsDBNull(2) ? null : reader.GetFieldValue<DateOnly>(2),
                    reader.GetInt32(3),
                    reader.IsDBNull(4) ? null : reader.GetFieldValue<DateOnly>(4),
                    reader.GetDecimal(5)
                )
            );
        }

        return rows;
    }

    private sealed record LegacyQuote(
        Guid Id,
        int Sequence,
        string Status,
        DateOnly? SentDate,
        DateOnly? ClosedDate,
        string? LossReason
    );

    private sealed record MigratedRow(
        int CurrentRevisionNo,
        DateOnly? QuoteSentDate,
        int RevisionNo,
        DateOnly? RevisionSentDate,
        decimal Amount
    );

    private sealed class NoTenant : ITenantContext
    {
        public Guid? OrganizationId => null;

        public Guid? UserId => null;
    }
}
