using System.Net;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Users;
using Microsoft.IdentityModel.JsonWebTokens;

namespace CompanyScorecard.WebAPI.IntegrationTests.Auth;

/// <summary>
/// Spec 0039 (ADR-0014): giriş zinciri başlatır, yenileme döndürür, tolerans ve yeniden kullanımda iptal, ömür
/// sınırları, rol/erişim denetimi, çıkış ve kiracı. AC-1, AC-3…AC-7, AC-9.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class RefreshSessionTests(ApiFactory factory)
{
    private const string RefreshInvalid = "auth.refresh_invalid";

    [Fact]
    public async Task Login_SetsHttpOnlySecureStrictCookie_BodyHasNoRefreshToken()
    {
        var (_, sales) = await factory.NewTenantAsync("Cookie");
        using var client = factory.CreateSecureClient();

        using var response = await client.LoginAsync(sales.Email, factory.Password);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var header = AuthRequests.RefreshSetCookies(response).ShouldHaveSingleItem();
        var attributes = header
            .Split(';')
            .Skip(1)
            .Select(a => a.Trim().ToLowerInvariant())
            .ToList();
        attributes.ShouldContain("httponly");
        attributes.ShouldContain("secure");
        attributes.ShouldContain("samesite=strict");
        attributes.ShouldContain("path=/api/auth");
        attributes.ShouldContain($"max-age={(int)TimeSpan.FromHours(12).TotalSeconds}");
        attributes.ShouldNotContain(a => a.StartsWith("domain", StringComparison.Ordinal));
        var cookie = AuthRequests.RefreshCookieValue(response)!;
        cookie.Length.ShouldBe(43, "32 bayt base64url");

        var body = await response.Content.ReadAsStringAsync();
        body.ShouldNotContain(cookie);
        body.ShouldNotContain("refresh", Case.Insensitive);
        using var json = await response.ReadJsonAsync();
        json.RootElement.EnumerateObject()
            .Select(p => p.Name)
            .ShouldBe(["accessToken", "expiresAt"], ignoreOrder: true);
        response.RequestMessage!.RequestUri!.ToString().ShouldNotContain(cookie);
    }

    [Fact]
    public async Task RefreshSession_StoresOnlyHash()
    {
        var (_, sales) = await factory.NewTenantAsync("Özet");
        using var client = factory.CreateSecureClient();
        var signedIn = await client.SignInAsync(factory, sales);
        using var refreshed = await client.RefreshAsync(signedIn.Cookie);
        var rotated = AuthRequests.RefreshCookieValue(refreshed)!;

        var session = (await factory.SessionsAsync(sales)).ShouldHaveSingleItem();

        session.TokenHash.ShouldBe(AuthRequests.Hash(rotated));
        session.PreviousTokenHash.ShouldBe(AuthRequests.Hash(signedIn.Cookie));
        session.OrganizationId.ShouldBe(sales.OrganizationId);
        foreach (var value in new[] { session.TokenHash, session.PreviousTokenHash! })
        {
            value.ShouldNotBe(signedIn.Cookie);
            value.ShouldNotBe(rotated);
        }
    }

    [Fact]
    public async Task Refresh_AfterAccessExpiry_IssuesNewAccessToken()
    {
        var (_, sales) = await factory.NewTenantAsync("Süre");
        var clock = factory.NewClock();
        using var app = factory.WithClock(clock);
        using var client = app.CreateSecureClient();
        var signedIn = await client.SignInAsync(factory, sales);

        clock.Advance(TimeSpan.FromMinutes(16));
        using (var stale = await client.CurrentAsync(signedIn.AccessToken))
        {
            stale.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using var refreshed = await client.RefreshAsync(signedIn.Cookie);

        refreshed.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var json = await refreshed.ReadJsonAsync();
        var token = json.RootElement.GetProperty("accessToken").GetString()!;
        json.RootElement.GetProperty("expiresAt")
            .GetDateTimeOffset()
            .ShouldBe(clock.GetUtcNow().AddMinutes(15));
        var rotated = AuthRequests.RefreshCookieValue(refreshed);
        rotated.ShouldNotBeNull();
        rotated.ShouldNotBe(signedIn.Cookie);
        using var current = await client.CurrentAsync(token);
        current.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Refresh_Idle12h_And_Absolute7d_Rejected()
    {
        var (_, sales) = await factory.NewTenantAsync("Ömür");
        var clock = factory.NewClock();
        using var app = factory.WithClock(clock);
        using var client = app.CreateSecureClient();

        // 11 sa 59 dk kullanılmamış token yenilenir.
        var first = await client.SignInAsync(factory, sales);
        clock.Advance(TimeSpan.FromHours(11) + TimeSpan.FromMinutes(59));
        using (var ok = await client.RefreshAsync(first.Cookie))
        {
            ok.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        // 12 sa 1 dk kullanılmamış token reddedilir.
        var idle = await client.SignInAsync(factory, sales);
        clock.Advance(TimeSpan.FromHours(12) + TimeSpan.FromMinutes(1));
        using (var rejected = await client.RefreshAsync(idle.Cookie))
        {
            await rejected.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, RefreshInvalid);
        }

        // Sürekli kullanılan zincir girişten 7 gün sonra reddedilir.
        var loginAt = clock.GetUtcNow();
        var cookie = (await client.SignInAsync(factory, sales)).Cookie;
        while (clock.GetUtcNow() + TimeSpan.FromHours(11) < loginAt.AddDays(7))
        {
            clock.Advance(TimeSpan.FromHours(11));
            using var rotated = await client.RefreshAsync(cookie);
            rotated.StatusCode.ShouldBe(HttpStatusCode.OK, clock.GetUtcNow().ToString("O"));
            cookie = AuthRequests.RefreshCookieValue(rotated)!;
            var maxAge = AuthRequests
                .RefreshSetCookies(rotated)
                .Single()
                .Split(';')
                .Select(a => a.Trim())
                .Single(a => a.StartsWith("max-age=", StringComparison.Ordinal));
            int.Parse(
                    maxAge["max-age=".Length..],
                    System.Globalization.CultureInfo.InvariantCulture
                )
                .ShouldBeLessThanOrEqualTo(
                    (int)(loginAt.AddDays(7) - clock.GetUtcNow()).TotalSeconds,
                    "cookie mutlak sınırı aşmaz"
                );
        }

        clock.SetUtcNow(loginAt.AddDays(7));
        using var expired = await client.RefreshAsync(cookie);
        await expired.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, RefreshInvalid);
    }

    [Fact]
    public async Task Refresh_ReuseWithin30s_NoRevoke_NoNewCookie()
    {
        var (_, sales) = await factory.NewTenantAsync("Tolerans");
        var clock = factory.NewClock();
        using var app = factory.WithClock(clock);
        using var client = app.CreateSecureClient();
        var signedIn = await client.SignInAsync(factory, sales);
        clock.Advance(TimeSpan.FromMinutes(14));
        using var first = await client.RefreshAsync(signedIn.Cookie);
        var rotated = AuthRequests.RefreshCookieValue(first)!;

        clock.Advance(TimeSpan.FromSeconds(30));
        using var again = await client.RefreshAsync(signedIn.Cookie);

        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        AuthRequests.RefreshSetCookies(again).ShouldBeEmpty("toleransta cookie değişmez");
        using (var json = await again.ReadJsonAsync())
        {
            using var current = await client.CurrentAsync(
                json.RootElement.GetProperty("accessToken").GetString()!
            );
            current.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var session = (await factory.SessionsAsync(sales)).ShouldHaveSingleItem();
        session.RevokedAt.ShouldBeNull();
        session.TokenHash.ShouldBe(AuthRequests.Hash(rotated));
        using var next = await client.RefreshAsync(rotated);
        next.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Refresh_Reuse_After30s_RevokesChain_LogsIdsOnly()
    {
        var (_, sales) = await factory.NewTenantAsync("Çalınma");
        var clock = factory.NewClock();
        using var app = factory.WithClock(clock);
        using var client = app.CreateSecureClient();
        var signedIn = await client.SignInAsync(factory, sales);
        clock.Advance(TimeSpan.FromMinutes(14));
        using var first = await client.RefreshAsync(signedIn.Cookie);
        var rotated = AuthRequests.RefreshCookieValue(first)!;

        clock.Advance(TimeSpan.FromSeconds(31));
        using var reused = await client.RefreshAsync(signedIn.Cookie);

        var problem = await reused.ShouldBeProblemAsync(
            HttpStatusCode.Unauthorized,
            RefreshInvalid
        );
        problem
            .GetProperty("title")
            .GetString()
            .ShouldBe("Oturumunuz sona erdi. Yeniden giriş yapın.");
        using (var current = await client.RefreshAsync(rotated))
        {
            await current.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, RefreshInvalid);
        }

        var session = (await factory.SessionsAsync(sales)).ShouldHaveSingleItem();
        session.RevokedAt.ShouldBe(clock.GetUtcNow());
        var warning = factory
            .CapturedLogs.Where(l =>
                l.StartsWith("Warning", StringComparison.Ordinal)
                && l.Contains(session.Id.ToString(), StringComparison.Ordinal)
            )
            .ShouldHaveSingleItem();
        warning.ShouldContain(sales.UserId.ToString());
        warning.ShouldContain(sales.OrganizationId.ToString());
        foreach (var secret in Secrets(signedIn.Cookie, rotated))
        {
            warning.ShouldNotContain(secret);
        }

        warning.ShouldNotContain(sales.Email);
    }

    [Fact]
    public async Task Refresh_Concurrent_OneRotation()
    {
        var (_, sales) = await factory.NewTenantAsync("Eşzamanlı");
        var barrier = new OnceBarrier(2);
        using var app = factory.WithReadBarrier(barrier);
        using var client = app.CreateSecureClient();
        var signedIn = await client.SignInAsync(factory, sales);

        var responses = await Task.WhenAll(
            client.RefreshAsync(signedIn.Cookie),
            client.RefreshAsync(signedIn.Cookie)
        );

        try
        {
            barrier.Arrived.ShouldBeGreaterThanOrEqualTo(2);
            responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.OK);
            var cookies = responses
                .Select(AuthRequests.RefreshCookieValue)
                .OfType<string>()
                .ToList();
            var rotated = cookies.ShouldHaveSingleItem(
                "tek döndürme: yalnız bir yanıt yeni cookie yazar"
            );
            var session = (await factory.SessionsAsync(sales)).ShouldHaveSingleItem();
            session.RevokedAt.ShouldBeNull();
            session.TokenHash.ShouldBe(AuthRequests.Hash(rotated));
            session.PreviousTokenHash.ShouldBe(AuthRequests.Hash(signedIn.Cookie));
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task Refresh_AfterRoleChangeOrDeactivate_Rejected_ChainsRevoked()
    {
        var (owner, sales) = await factory.NewTenantAsync("Rol");
        var finance = await factory.AddUserAsync(owner, "Finans Rol", UserRole.Finance);
        using var client = factory.CreateSecureClient();
        var ownerToken = await client.TokenForAsync(factory, owner);
        var salesFirst = await client.SignInAsync(factory, sales);
        var salesSecond = await client.SignInAsync(factory, sales);
        var financeSession = await client.SignInAsync(factory, finance);

        var salesRow = await client.RowAsync(ownerToken, sales.UserId);
        using (
            var changed = await client.ChangeRoleAsync(
                ownerToken,
                sales.UserId,
                UserRole.Finance,
                salesRow.Ver()
            )
        )
        {
            await changed.ShouldBeNoContentAsync();
        }

        foreach (var cookie in new[] { salesFirst.Cookie, salesSecond.Cookie })
        {
            using var rejected = await client.RefreshAsync(cookie);
            await rejected.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, RefreshInvalid);
        }

        (await factory.SessionsAsync(sales)).ShouldAllBe(s => s.RevokedAt != null);

        var financeRow = await client.RowAsync(ownerToken, finance.UserId);
        using (
            var deactivated = await client.DeactivateAsync(
                ownerToken,
                finance.UserId,
                financeRow.Ver()
            )
        )
        {
            await deactivated.ShouldBeNoContentAsync();
        }

        using (var rejected = await client.RefreshAsync(financeSession.Cookie))
        {
            await rejected.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, RefreshInvalid);
        }

        (await factory.SessionsAsync(finance)).ShouldAllBe(s => s.RevokedAt != null);
        (await factory.SessionsAsync(owner)).ShouldAllBe(s => s.RevokedAt == null);
    }

    [Fact]
    public async Task Refresh_NewAccessToken_CarriesCurrentRoleAndSv()
    {
        var (owner, sales) = await factory.NewTenantAsync("Güncel");
        using var client = factory.CreateSecureClient();
        var ownerToken = await client.TokenForAsync(factory, owner);
        var row = await client.RowAsync(ownerToken, sales.UserId);
        using (
            var changed = await client.ChangeRoleAsync(
                ownerToken,
                sales.UserId,
                UserRole.Finance,
                row.Ver()
            )
        )
        {
            await changed.ShouldBeNoContentAsync();
        }

        var signedIn = await client.SignInAsync(factory, sales);
        using var refreshed = await client.RefreshAsync(signedIn.Cookie);

        refreshed.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var json = await refreshed.ReadJsonAsync();
        var jwt = new JsonWebToken(json.RootElement.GetProperty("accessToken").GetString()!);
        jwt.GetClaim("role").Value.ShouldBe("finance");
        jwt.GetClaim("sv").Value.ShouldBe("2");
        jwt.GetClaim("sub").Value.ShouldBe(sales.UserId.ToString());
        jwt.GetClaim("org_id").Value.ShouldBe(sales.OrganizationId.ToString());
    }

    [Fact]
    public async Task Refresh_TenantFromRecordOnly()
    {
        var (_, salesA) = await factory.NewTenantAsync("Kiracı A");
        var (_, salesB) = await factory.NewTenantAsync("Kiracı B");
        using var client = factory.CreateSecureClient();
        var a = await client.SignInAsync(factory, salesA);
        var b = await client.SignInAsync(factory, salesB);

        using var forA = await client.RefreshAsync(
            a.Cookie,
            body: new
            {
                organizationId = salesB.OrganizationId,
                userId = salesB.UserId,
                orgId = salesB.OrganizationId,
            }
        );
        using var forB = await client.RefreshAsync(b.Cookie);

        forA.StatusCode.ShouldBe(HttpStatusCode.OK);
        forB.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var jsonA = await forA.ReadJsonAsync();
        using var jsonB = await forB.ReadJsonAsync();
        var tokenA = jsonA.RootElement.GetProperty("accessToken").GetString()!;
        var jwtA = new JsonWebToken(tokenA);
        jwtA.GetClaim("org_id").Value.ShouldBe(salesA.OrganizationId.ToString());
        jwtA.GetClaim("sub").Value.ShouldBe(salesA.UserId.ToString());
        new JsonWebToken(jsonB.RootElement.GetProperty("accessToken").GetString()!)
            .GetClaim("org_id")
            .Value.ShouldBe(salesB.OrganizationId.ToString());
        using var current = await client.CurrentAsync(tokenA);
        (await current.ReadElementAsync())
            .GetProperty("organizationName")
            .GetString()
            .ShouldBe(salesA.OrganizationName);
        (await factory.SessionsAsync(salesB)).ShouldAllBe(s =>
            s.OrganizationId == salesB.OrganizationId
        );
    }

    [Fact]
    public async Task Logout_RevokesChain_ClearsCookie()
    {
        var (_, sales) = await factory.NewTenantAsync("Çıkış");
        using var client = factory.CreateSecureClient();
        var signedIn = await client.SignInAsync(factory, sales);
        var other = await client.SignInAsync(factory, sales);

        using var logout = await client.LogoutAsync(signedIn.Cookie);

        logout.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var cleared = AuthRequests.RefreshSetCookies(logout).ShouldHaveSingleItem();
        cleared.ShouldStartWith("scorecard_refresh=;");
        cleared.ShouldContain("expires=Thu, 01 Jan 1970 00:00:00 GMT", Case.Insensitive);
        cleared.ShouldContain("path=/api/auth", Case.Insensitive);
        using (var refreshed = await client.RefreshAsync(signedIn.Cookie))
        {
            await refreshed.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, RefreshInvalid);
        }

        var sessions = await factory.SessionsAsync(sales);
        sessions.Count.ShouldBe(2);
        sessions
            .Single(s => s.TokenHash == AuthRequests.Hash(signedIn.Cookie))
            .RevokedAt.ShouldNotBeNull();
        sessions
            .Single(s => s.TokenHash == AuthRequests.Hash(other.Cookie))
            .RevokedAt.ShouldBeNull("yalnız o zincir");

        // Idempotent: aynı cookie, bilinmeyen cookie ve cookie'siz çıkış da 204.
        foreach (var cookie in new[] { signedIn.Cookie, "bilinmeyen-token", null })
        {
            using var again = await client.LogoutAsync(cookie);
            again.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }
    }

    [Fact]
    public async Task Refresh_MissingOrUnknownCookie_SameResponse_ClearsCookie()
    {
        using var client = factory.CreateSecureClient();

        using var missing = await client.RefreshAsync(null);
        using var unknown = await client.RefreshAsync("bilinmeyen-token");

        var a = await missing.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, RefreshInvalid);
        var b = await unknown.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, RefreshInvalid);
        a.GetProperty("title").GetString().ShouldBe(b.GetProperty("title").GetString());
        AuthRequests
            .RefreshSetCookies(unknown)
            .ShouldHaveSingleItem()
            .ShouldStartWith("scorecard_refresh=;");
    }

    [Fact]
    public async Task OtherEndpoints_IgnoreRefreshCookie()
    {
        var (_, sales) = await factory.NewTenantAsync("Başlık");
        using var client = factory.CreateSecureClient();
        var signedIn = await client.SignInAsync(factory, sales);

        using var response = await client.SendAuthAsync(
            HttpMethod.Get,
            "/api/organizations/current",
            signedIn.Cookie,
            ApiFactory.AllowedOrigin
        );

        await response.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    private static string[] Secrets(params string[] cookies) =>
        [.. cookies, .. cookies.Select(AuthRequests.Hash)];
}
