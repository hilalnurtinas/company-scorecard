using System.Security.Cryptography;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Testcontainers.PostgreSql;

namespace CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

/// <summary>
/// Her çalıştırma kendi PostgreSQL 17 konteynerini açar, migration uygular, kendi kullanıcılarını üretir
/// ve sonunda konteyneri durdurup siler (Resource hygiene 1 ve 5). Saat <see cref="FakeTimeProvider"/>.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:17")
        .WithDatabase("scorecard_test")
        .WithUsername("scorecard_test")
        .WithPassword(RandomSecret())
        .Build();

    private readonly string _signingKey = RandomSecret() + RandomSecret();

    /// <summary>Testin kendi ürettiği (eksik claim'li) token'ları imzalamak için.</summary>
    public string SigningKey => _signingKey;

    public FakeTimeProvider Clock { get; } =
        new(new DateTimeOffset(2026, 12, 6, 9, 0, 0, TimeSpan.Zero));

    /// <summary>Test kullanıcılarının parolası: her çalıştırmada rastgele, repoda değil.</summary>
    public string Password { get; } = "T-" + RandomSecret();

    public TestTenant TenantA { get; private set; } = null!;

    public TestTenant TenantB { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _database.StartAsync();
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ScorecardDbContext>();
        await db.Database.MigrateAsync();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHashService>();
        TenantA = AddTenant(
            db,
            hasher,
            "Anadolu Test Mühendislik A.Ş.",
            "ali.yilmaz@a-test.example",
            "Ali Yılmaz",
            UserRole.Owner
        );
        TenantB = AddTenant(
            db,
            hasher,
            "Batı Test Lojistik Ltd.",
            "berna.kaya@b-test.example",
            "Berna Kaya",
            UserRole.Sales
        );
        await db.SaveChangesAsync();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        await _database.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", _database.GetConnectionString());
        builder.UseSetting("Jwt:SigningKey", _signingKey);
        builder.UseSetting("Seed:Password", string.Empty);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
        });
    }

    private TestTenant AddTenant(
        ScorecardDbContext db,
        IPasswordHashService hasher,
        string organizationName,
        string email,
        string fullName,
        UserRole role
    )
    {
        var now = Clock.GetUtcNow();
        var organization = Organization.Create(organizationName, now);
        var user = User.Create(organization.Id, email, fullName, hasher.Hash(Password), role, now);
        db.Organizations.Add(organization);
        db.Users.Add(user);
        return new TestTenant(
            organization.Id,
            organization.Name,
            user.Email,
            user.FullName,
            role.ToName(),
            user.Id
        );
    }

    private static string RandomSecret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
}

public sealed record TestTenant(
    Guid OrganizationId,
    string OrganizationName,
    string Email,
    string UserName,
    string Role,
    Guid UserId
);

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
