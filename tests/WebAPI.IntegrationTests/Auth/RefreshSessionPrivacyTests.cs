using System.Net;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Auth;

/// <summary>
/// Spec 0039 Req 11 (AC-10, KVKK): zincir kaydında IP, tarayıcı bilgisi ve e-posta yok; token, özeti ve cookie değeri
/// hiçbir log satırında, hata yanıtında ve olay kaydında yok. Kurum silinince zincirlerin silinmesi
/// <c>OrganizationPurgeTests</c>'te.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class RefreshSessionPrivacyTests(ApiFactory factory)
{
    [Fact]
    public async Task RefreshSessions_NoPersonalDataColumns()
    {
        List<string> columns = [];
        await factory.WithTenantDbAsync(factory.TenantA, async db =>
            columns = await db
                .Database.SqlQueryRaw<string>(
                    "SELECT column_name AS \"Value\" FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'refresh_sessions'"
                )
                .ToListAsync()
        );

        columns.ShouldBe(
            [
                "id",
                "organization_id",
                "user_id",
                "session_version",
                "token_hash",
                "previous_token_hash",
                "rotated_at",
                "created_at",
                "last_used_at",
                "absolute_expires_at",
                "revoked_at",
            ],
            ignoreOrder: true
        );
    }

    [Fact]
    public async Task Auth_Logs_NoTokenOrHash()
    {
        var (_, sales) = await factory.NewTenantAsync("Log");
        var clock = factory.NewClock();
        using var app = factory.WithClock(clock);
        using var client = app.CreateSecureClient();
        var cookies = new List<string>();
        var bodies = new List<string>();

        // Giriş, döndürme, tolerans, tolerans sonrası yeniden kullanım (iptal), iptal edilmiş zincir, çıkış.
        var first = await client.SignInAsync(factory, sales);
        cookies.Add(first.Cookie);
        clock.Advance(TimeSpan.FromMinutes(14));
        using (var rotated = await client.RefreshAsync(first.Cookie))
        {
            cookies.Add(AuthRequests.RefreshCookieValue(rotated)!);
            bodies.Add(await rotated.Content.ReadAsStringAsync());
        }

        clock.Advance(TimeSpan.FromSeconds(10));
        using (var grace = await client.RefreshAsync(first.Cookie))
        {
            grace.StatusCode.ShouldBe(HttpStatusCode.OK);
            bodies.Add(await grace.Content.ReadAsStringAsync());
        }

        clock.Advance(TimeSpan.FromMinutes(1));
        foreach (var cookie in cookies.ToList())
        {
            using var rejected = await client.RefreshAsync(cookie);
            rejected.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            bodies.Add(await rejected.Content.ReadAsStringAsync());
        }

        var second = await client.SignInAsync(factory, sales);
        cookies.Add(second.Cookie);
        using (var logout = await client.LogoutAsync(second.Cookie))
        {
            logout.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        using (var foreign = await client.RefreshAsync(second.Cookie, "https://kotu.example"))
        {
            bodies.Add(await foreign.Content.ReadAsStringAsync());
        }

        var secrets = cookies.Concat(cookies.Select(AuthRequests.Hash)).ToList();
        var logs = factory.CapturedLogs;
        logs.ShouldNotBeEmpty();
        foreach (var secret in secrets)
        {
            logs.ShouldNotContain(l => l.Contains(secret, StringComparison.Ordinal));
            bodies.ShouldNotContain(b => b.Contains(secret, StringComparison.Ordinal));
        }

        List<string> events = [];
        await factory.WithTenantDbAsync(sales, async db =>
            events = await db.EventLog.AsNoTracking().Select(e => e.EntityType).ToListAsync()
        );
        events.ShouldBeEmpty("giriş, yenileme ve çıkış olay kaydına yazılmaz");
    }
}
