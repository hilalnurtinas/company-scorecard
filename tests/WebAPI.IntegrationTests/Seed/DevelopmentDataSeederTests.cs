using System.Security.Cryptography;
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
/// zamanları İstanbul ofsetiyle kurulur; timestamptz'e yalnız UTC yazılabilir (Known trap 1). Kendi
/// PostgreSQL 17 konteyneri: tohum uydurma kurumlar ekler, paylaşılan test veritabanına dokunmaz.
/// </summary>
[Trait("Category", "Integration")]
public sealed class DevelopmentDataSeederTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:17")
        .WithDatabase("scorecard_seed")
        .WithUsername("scorecard_test")
        .WithPassword(RandomSecret())
        .Build();

    public Task InitializeAsync() => _database.StartAsync();

    public Task DisposeAsync() => _database.DisposeAsync().AsTask();

    [Fact]
    public async Task Seed_EmptyDatabase_WritesSampleTargetsWithoutError()
    {
        await using var factory = new SeedFactory(_database.GetConnectionString());
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope
                .ServiceProvider.GetRequiredService<ScorecardDbContext>()
                .Database.MigrateAsync();
            await scope
                .ServiceProvider.GetRequiredService<DevelopmentDataSeeder>()
                .SeedAsync(CancellationToken.None);
        }

        await using var connection = new NpgsqlConnection(_database.GetConnectionString());
        await connection.OpenAsync();
        (await CountAsync(connection, "targets")).ShouldBe(7);
        (await CountAsync(connection, "target_changes")).ShouldBe(8);
    }

    private static async Task<long> CountAsync(NpgsqlConnection connection, string table)
    {
        await using var command = new NpgsqlCommand($"SELECT count(*) FROM {table}", connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static string RandomSecret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

    private sealed class SeedFactory(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Default", connectionString);
            builder.UseSetting("Jwt:SigningKey", RandomSecret() + RandomSecret());
            builder.UseSetting(DevelopmentDataSeeder.PasswordKey, "T-" + RandomSecret());
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(
                    new FakeTimeProvider(new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero))
                );
            });
        }
    }
}
