using System.Net;
using System.Security.Cryptography;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace CompanyScorecard.WebAPI.IntegrationTests.Auth;

/// <summary>
/// Spec 0039 Req 10 (AC-9): yenileme ve çıkış yalnız POST ve yalnız uygulamanın kökünden; giriş, yenileme ve çıkış hız
/// sınırlı (429); izinli kök Development dışında zorunlu.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class AuthGuardTests(ApiFactory factory)
{
    [Fact]
    public async Task RefreshAndLogout_GetOrForeignOrigin_Rejected()
    {
        var (_, sales) = await factory.NewTenantAsync("Köken");
        using var client = factory.CreateSecureClient();
        var signedIn = await client.SignInAsync(factory, sales);

        foreach (var url in new[] { "/api/auth/refresh", "/api/auth/logout" })
        {
            using var get = await client.SendAuthAsync(
                HttpMethod.Get,
                url,
                signedIn.Cookie,
                ApiFactory.AllowedOrigin
            );
            get.StatusCode.ShouldBe(HttpStatusCode.MethodNotAllowed, url);
            AuthRequests.RefreshSetCookies(get).ShouldBeEmpty(url);

            foreach (
                var origin in new[]
                {
                    "https://kotu.example",
                    "null",
                    ApiFactory.AllowedOrigin + ".kotu.example",
                    "http://karne.test",
                    null,
                }
            )
            {
                using var foreign = await client.SendAuthAsync(
                    HttpMethod.Post,
                    url,
                    signedIn.Cookie,
                    origin
                );
                await foreign.ShouldBeProblemAsync(
                    HttpStatusCode.Forbidden,
                    "auth.origin_rejected"
                );
                AuthRequests.RefreshSetCookies(foreign).ShouldBeEmpty($"{url} {origin}");
            }
        }

        // Hiçbiri zinciri değiştirmedi: aynı token hâlâ güncel ve döndürülmemiş.
        var session = (await factory.SessionsAsync(sales)).ShouldHaveSingleItem();
        session.RevokedAt.ShouldBeNull();
        session.PreviousTokenHash.ShouldBeNull();
        using var allowed = await client.RefreshAsync(signedIn.Cookie);
        allowed.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Auth_RateLimit_429()
    {
        using var app = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Auth:RateLimit:LoginPermitLimit", "2");
            builder.UseSetting("Auth:RateLimit:RefreshPermitLimit", "2");
            builder.UseSetting("Auth:RateLimit:LogoutPermitLimit", "2");
            builder.UseSetting("Auth:RateLimit:WindowSeconds", "3600");
        });
        using var client = app.CreateSecureClient();

        for (var i = 0; i < 2; i++)
        {
            using var login = await client.LoginAsync(factory.TenantA.Email, "yanlis-parola");
            login.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            using var refresh = await client.RefreshAsync(null);
            refresh.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            using var logout = await client.LogoutAsync(null);
            logout.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        using var limitedLogin = await client.LoginAsync(factory.TenantA.Email, factory.Password);
        using var limitedRefresh = await client.RefreshAsync(null);
        using var limitedLogout = await client.LogoutAsync(null);

        foreach (var limited in new[] { limitedLogin, limitedRefresh, limitedLogout })
        {
            var problem = await limited.ShouldBeProblemAsync(
                HttpStatusCode.TooManyRequests,
                "request.rate_limited"
            );
            problem.GetProperty("title").GetString().ShouldBe(AuthRateLimits.Title);
            limited.Headers.RetryAfter.ShouldNotBeNull();
            AuthRequests.RefreshSetCookies(limited).ShouldBeEmpty();
        }

        // Paylaşılan uygulama (yüksek sınır) bu sınırdan etkilenmez.
        using var shared = factory.CreateSecureClient();
        using var ok = await shared.LoginAsync(factory.TenantA.Email, factory.Password);
        ok.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public void AuthOptions_MissingOrigin_FailsOutsideDevelopment()
    {
        using (var production = new ProductionFactory(allowedOrigin: null))
        {
            var error = Should.Throw<OptionsValidationException>(() =>
                production.CreateClient().Dispose()
            );
            error.Failures.ShouldContain(AuthOptionsValidator.MissingOriginMessage);
        }

        using (var configured = new ProductionFactory("https://karne.example"))
        {
            configured.CreateClient().Dispose();
            configured
                .Services.GetRequiredService<IOptions<AuthOptions>>()
                .Value.AllowedOrigin.ShouldBe("https://karne.example");
        }

        // Development'ta tanımsız kök başlangıcı durdurmaz (geliştirmede appsettings.Development.json verir).
        new AuthOptionsValidator(new FixedEnvironment("Development"))
            .Validate(null, new AuthOptions())
            .Succeeded.ShouldBeTrue();
        new AuthOptionsValidator(new FixedEnvironment("Staging"))
            .Validate(null, new AuthOptions())
            .Failed.ShouldBeTrue();
        new AuthOptionsValidator(new FixedEnvironment("Production"))
            .Validate(null, new AuthOptions { AllowedOrigin = "https://karne.example/yol" })
            .Failed.ShouldBeTrue("kök yol taşımaz");
    }

    private sealed class FixedEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "test";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }

    /// <summary>
    /// Testing dışında bir ortamda açılan uygulama: diğer zorunlu ayarlar verilir, yalnız izinli kök değişir. Veritabanına
    /// bağlanmaz (Production'da migration ve tohum çalışmaz).
    /// </summary>
    private sealed class ProductionFactory(string? allowedOrigin, string environment = "Production")
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("ConnectionStrings:Default", "Host=localhost;Database=yok");
            builder.UseSetting("Jwt:SigningKey", Secret() + Secret());
            builder.UseSetting("WeeklySummary:TokenKey", Secret() + Secret());
            builder.UseSetting("WeeklySummary:AppBaseUrl", "https://karne.example");
            builder.UseSetting("WeeklySummary:From", "Şirket Karnesi <ozet@karne.example>");
            builder.UseSetting("WeeklySummary:SchedulerEnabled", "false");
            builder.UseSetting("Smtp:Host", "localhost");
            builder.UseSetting("Smtp:Security", "StartTls");
            builder.UseSetting("Auth:AllowedOrigin", allowedOrigin ?? string.Empty);
        }

        private static string Secret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    }
}
