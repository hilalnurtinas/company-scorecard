using System.Security.Cryptography;
using CompanyScorecard.Application.Common.Notifications;
using CompanyScorecard.Application.Common.Persistence;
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
using Microsoft.Extensions.Logging;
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

    private readonly CapturingLoggerProvider _logs = new();

    /// <summary>Testin kendi ürettiği (eksik claim'li) token'ları imzalamak için.</summary>
    public string SigningKey => _signingKey;

    /// <summary>Kullanıcı deposunun sahip sayımı kancaları (review 0024 H-1 yarış testi).</summary>
    public OwnerCountHooks OwnerCountHooks { get; } = new();

    /// <summary>Müşteri bağlantısı yarış testleri (spec 0029 review 1 M-1).</summary>
    public ShareLinkHooks ShareLinkHooks { get; } = new();

    /// <summary>Haftalık özet yarış testleri (review 0038 L-1).</summary>
    public WeeklySummaryHooks WeeklySummaryHooks { get; } = new();

    /// <summary>Haftalık özetin (spec 0038) sahte göndericisi: gerçek SMTP yok.</summary>
    public FakeEmailSender Mail { get; } = new();

    /// <summary>E-postadaki bağlantıların kökü (spec 0038 Req 9).</summary>
    public const string AppBaseUrl = "https://karne.test";

    /// <summary>Uygulamanın kendi kökü (spec 0039 Req 10): yenileme ve çıkış yalnız bu <c>Origin</c>'den.</summary>
    public const string AllowedOrigin = AppBaseUrl;

    public FakeTimeProvider Clock { get; } =
        new(new DateTimeOffset(2026, 12, 6, 9, 0, 0, TimeSpan.Zero));

    /// <summary>Test kullanıcılarının parolası: her çalıştırmada rastgele, repoda değil.</summary>
    public string Password { get; } = "T-" + RandomSecret();

    public TestTenant TenantA { get; private set; } = null!;

    public TestTenant TenantB { get; private set; } = null!;

    /// <summary>A kurumunun Satış kullanıcısı.</summary>
    public TestTenant TenantASales { get; private set; } = null!;

    /// <summary>A kurumunun Finans kullanıcısı.</summary>
    public TestTenant TenantAFinance { get; private set; } = null!;

    /// <summary>A kurumunun Görüntüleyici kullanıcısı.</summary>
    public TestTenant TenantAViewer { get; private set; } = null!;

    /// <summary>
    /// Uygulamanın ürettiği tüm log satırları (her kategori, <c>Trace</c> düzeyinden): biçimlenmiş mesaj
    /// ve varsa istisna metni. KVKK testleri (spec 0005, AC-9) bunun üzerinde çalışır.
    /// </summary>
    public IReadOnlyList<string> CapturedLogs => _logs.Messages;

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
        TenantASales = AddUser(
            db,
            hasher,
            TenantA,
            "selin.sahin@a-test.example",
            "Selin Şahin",
            UserRole.Sales
        );
        TenantAFinance = AddUser(
            db,
            hasher,
            TenantA,
            "fatih.ozdemir@a-test.example",
            "Fatih Özdemir",
            UserRole.Finance
        );
        TenantAViewer = AddUser(
            db,
            hasher,
            TenantA,
            "gizem.cakir@a-test.example",
            "Gizem Çakır",
            UserRole.Viewer
        );
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Teste özgü yeni kurum ve kullanıcısı (spec 0006): kurum ve yıl başına sayaç gibi kurum genelindeki
    /// durumu sınayan testler paylaşılan kurumları etkilemeden kendi kurumlarında çalışır.
    /// </summary>
    public async Task<TestTenant> AddTenantAsync(string organizationName, UserRole role)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ScorecardDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHashService>();
        var tenant = AddTenant(
            db,
            hasher,
            organizationName,
            UniqueEmail(),
            $"Test Sahibi {organizationName}",
            role
        );
        await db.SaveChangesAsync();
        return tenant;
    }

    /// <summary>Var olan kuruma teste özgü yeni kullanıcı (spec 0006).</summary>
    public async Task<TestTenant> AddUserAsync(TestTenant tenant, string fullName, UserRole role)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ScorecardDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHashService>();
        var user = AddUser(db, hasher, tenant, UniqueEmail(), fullName, role);
        await db.SaveChangesAsync();
        return user;
    }

    /// <summary>
    /// Kurumun kendi kiracı bağlamıyla açılan <see cref="ScorecardDbContext"/> üzerinde iş yapar (kiracı
    /// filtresi atlanmaz): testin hazırlık adımları API'nin sunmadığı durumları (ör. sayaç değeri, rol
    /// değişikliği) kurar ve veritabanını doğrudan okur.
    /// </summary>
    public async Task WithTenantDbAsync(TestTenant tenant, Func<ScorecardDbContext, Task> action)
    {
        await using var scope = Services.CreateAsyncScope();
        var options = scope.ServiceProvider.GetRequiredService<
            DbContextOptions<ScorecardDbContext>
        >();
        await using var db = new ScorecardDbContext(
            options,
            new FixedTenantContext(tenant.OrganizationId, tenant.UserId)
        );
        await action(db);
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
        builder.UseSetting("WeeklySummary:TokenKey", RandomSecret() + RandomSecret());
        builder.UseSetting("WeeklySummary:AppBaseUrl", AppBaseUrl);
        builder.UseSetting("WeeklySummary:From", "Şirket Karnesi <ozet@karne.test>");
        builder.UseSetting("WeeklySummary:SchedulerEnabled", "false");
        // Spec 0039: yenileme ve çıkış yalnız bu kökten; paylaşılan uygulamada hız sınırı testleri yavaşlatmasın diye
        // yüksek (sınırın kendisi Auth_RateLimit_429'da düşük sınırlı ayrı uygulamayla sınanır).
        builder.UseSetting("Auth:AllowedOrigin", AllowedOrigin);
        builder.UseSetting("Auth:RateLimit:LoginPermitLimit", "100000");
        builder.UseSetting("Auth:RateLimit:RefreshPermitLimit", "100000");
        builder.UseSetting("Auth:RateLimit:LogoutPermitLimit", "100000");
        builder.ConfigureLogging(logging =>
        {
            logging.AddProvider(_logs);
            logging.AddFilter<CapturingLoggerProvider>(category: null, LogLevel.Trace);
        });
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(Mail);

            // Yarış testleri (review 0024 H-1): kullanıcı deposu sahip sayımından sonra kanca çağırır.
            var users = services.Single(d => d.ServiceType == typeof(IUserRepository));
            services.Remove(users);
            services.AddScoped<IUserRepository>(sp => new HookedUserRepository(
                (IUserRepository)ActivatorUtilities.CreateInstance(sp, users.ImplementationType!),
                sp.GetRequiredService<ITenantContext>(),
                OwnerCountHooks
            ));

            // Yarış testleri (spec 0029 review 1 M-1): bağlantı deposu açık bağlantıları okuduktan sonra buluşur.
            var links = services.Single(d => d.ServiceType == typeof(IQuoteShareLinkRepository));
            services.Remove(links);
            services.AddScoped<IQuoteShareLinkRepository>(sp => new HookedQuoteShareLinkRepository(
                (IQuoteShareLinkRepository)
                    ActivatorUtilities.CreateInstance(sp, links.ImplementationType!),
                sp.GetRequiredService<ITenantContext>(),
                ShareLinkHooks
            ));

            // Yarış testleri (review 0038 L-1): özet deposu haftanın gönderim kayıtlarını okuduktan sonra buluşur.
            var summaries = services.Single(d => d.ServiceType == typeof(IWeeklySummaryStore));
            services.Remove(summaries);
            services.AddScoped<IWeeklySummaryStore>(sp => new HookedWeeklySummaryStore(
                (IWeeklySummaryStore)
                    ActivatorUtilities.CreateInstance(sp, summaries.ImplementationType!),
                sp.GetRequiredService<ITenantContext>(),
                WeeklySummaryHooks
            ));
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

    private TestTenant AddUser(
        ScorecardDbContext db,
        IPasswordHashService hasher,
        TestTenant tenant,
        string email,
        string fullName,
        UserRole role
    )
    {
        var user = User.Create(
            tenant.OrganizationId,
            email,
            fullName,
            hasher.Hash(Password),
            role,
            Clock.GetUtcNow()
        );
        db.Users.Add(user);
        return tenant with
        {
            Email = user.Email,
            UserName = user.FullName,
            Role = role.ToName(),
            UserId = user.Id,
        };
    }

    private static string UniqueEmail() => $"u{Guid.NewGuid():N}@x-test.example";

    private sealed record FixedTenantContext(Guid? OrganizationId, Guid? UserId) : ITenantContext;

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
