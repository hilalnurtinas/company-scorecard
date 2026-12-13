using System.Net;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Users;

/// <summary>Spec 0024 — AC-1 (davet: bağlantı bir kez, yalnız özet; e-posta kuralları) ve Req 5 (yeni bağlantı, geri alma).</summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class UserInvitationTests(ApiFactory factory)
{
    private async Task<(TestTenant Owner, string OwnerToken, HttpClient Client)> TenantAsync(
        string name
    )
    {
        var client = factory.CreateClient();
        var owner = await factory.AddTenantAsync(
            $"Davet {name} {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        return (owner, await client.TokenForAsync(factory, owner), client);
    }

    [Fact]
    public async Task Invite_ReturnsLinkOnce_StoresHashOnly()
    {
        var (owner, ownerToken, client) = await TenantAsync("Bağlantı");
        var email = $"Can.{CustomerRequests.NewToken()}@Boreas.Example";

        using var response = await client.InviteAsync(
            ownerToken,
            "  Can Öztürk ",
            email,
            UserRole.Sales
        );
        response.StatusCode.ShouldBe(
            HttpStatusCode.Created,
            await response.Content.ReadAsStringAsync()
        );
        var body = await response.ReadElementAsync();
        var token = body.GetProperty("token").GetString()!;
        token.Length.ShouldBeGreaterThanOrEqualTo(43);
        DateTimeOffset
            .Parse(
                body.GetProperty("expiresAt").GetString()!,
                System.Globalization.CultureInfo.InvariantCulture
            )
            .ShouldBe(factory.Clock.GetUtcNow() + TimeSpan.FromDays(7));

        UserInvitation stored = null!;
        await factory.WithTenantDbAsync(owner, async db =>
            stored = await db.UserInvitations.AsNoTracking().SingleAsync()
        );
        stored.TokenHash.ShouldBe(UserInvitation.Hash(token));
        stored.TokenHash.ShouldNotContain(token);
        stored.Email.ShouldBe(email.ToLowerInvariant());
        stored.FullName.ShouldBe("Can Öztürk");

        var rows = await client.ListUsersOkAsync(ownerToken);
        var row = rows.Single(r => r.GetProperty("isInvitation").GetBoolean());
        row.GetProperty("status").GetString().ShouldBe("pending");
        row.GetProperty("role").GetString().ShouldBe("sales");
        (
            await client
                .ListUsersAsync(ownerToken)
                .ContinueWith(t => t.Result.Content.ReadAsStringAsync())
                .Unwrap()
        ).ShouldNotContain(token);
        // Sıra: etkinler, davetler.
        rows.First().GetProperty("isInvitation").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Invite_InvalidOrUsedEmail_Rejected()
    {
        var (owner, ownerToken, client) = await TenantAsync("E-posta");
        var other = await factory.AddTenantAsync(
            $"Davet Başka {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        var pending = $"bekleyen.{CustomerRequests.NewToken()}@boreas.example";
        _ = await client.InviteOkAsync(ownerToken, "Bekleyen", pending);

        foreach (
            var (name, email, field, message) in new[]
            {
                ("Ad", "gecersiz", "email", "Geçerli bir e-posta yazın."),
                ("Ad", "a b@boreas.example", "email", "Geçerli bir e-posta yazın."),
                ("Ad", "kim@localhost", "email", "Geçerli bir e-posta yazın."),
                (
                    "",
                    $"bos.{CustomerRequests.NewToken()}@boreas.example",
                    "fullName",
                    "Ad 1–200 karakter olmalı."
                ),
                ("Ad", owner.Email.ToUpperInvariant(), "email", "Bu e-posta kullanılamıyor."),
                ("Ad", other.Email, "email", "Bu e-posta kullanılamıyor."),
                ("Ad", pending, "email", "Bu e-posta kullanılamıyor."),
            }
        )
        {
            using var response = await client.InviteAsync(ownerToken, name, email);
            var problem = await response.ShouldBeProblemAsync(
                HttpStatusCode.BadRequest,
                "request.validation_failed"
            );
            problem.GetProperty("errors").GetProperty(field)[0].GetString().ShouldBe(message);
            // İleti değeri ya da başka kurumu söylemez.
            problem.ToString().ShouldNotContain(other.OrganizationName);
        }
    }

    [Fact]
    public async Task RenewAndRevoke_ChangeLinkAndRemoveFromList()
    {
        var (owner, ownerToken, client) = await TenantAsync("Yenile");
        var (id, oldToken) = await client.InviteOkAsync(
            ownerToken,
            "Yenilenen",
            $"yenile.{CustomerRequests.NewToken()}@boreas.example"
        );
        var row = await client.RowAsync(ownerToken, id);

        using var renewed = await client.RenewAsync(ownerToken, id, row.Ver());
        renewed.StatusCode.ShouldBe(HttpStatusCode.OK, await renewed.Content.ReadAsStringAsync());
        var newToken = (await renewed.ReadElementAsync()).GetProperty("token").GetString()!;
        newToken.ShouldNotBe(oldToken);
        string hash = string.Empty;
        await factory.WithTenantDbAsync(owner, async db =>
            hash = (await db.UserInvitations.AsNoTracking().SingleAsync(i => i.Id == id)).TokenHash
        );
        hash.ShouldBe(UserInvitation.Hash(newToken));

        using (var stale = await client.RevokeAsync(ownerToken, id, row.Ver()))
        {
            await stale.ShouldBeProblemAsync(HttpStatusCode.Conflict, "user.concurrency_conflict");
        }

        row = await client.RowAsync(ownerToken, id);
        using (var revoked = await client.RevokeAsync(ownerToken, id, row.Ver()))
        {
            await revoked.ShouldBeNoContentAsync();
        }

        (await client.ListUsersOkAsync(ownerToken)).ShouldNotContain(r =>
            r.GetProperty("id").GetGuid() == id
        );
        using (var again = await client.RenewAsync(ownerToken, id, row.Ver()))
        {
            await again.ShouldBeProblemAsync(HttpStatusCode.Conflict, "user.concurrency_conflict");
        }

        EventLogEntry[] events = [];
        await factory.WithTenantDbAsync(owner, async db =>
            events = await db
                .EventLog.AsNoTracking()
                .Where(e => e.EntityId == id)
                .OrderBy(e => e.Sequence)
                .ToArrayAsync()
        );
        events
            .Select(e => e.Type)
            .ShouldBe([
                EventLogType.UserInvited,
                EventLogType.UserInvitationRenewed,
                EventLogType.UserInvitationRevoked,
            ]);
    }

    [Fact]
    public async Task ExpiredInvitation_ListedAsExpired_DoesNotBlockEmail()
    {
        var (owner, ownerToken, client) = await TenantAsync("Süre");
        var email = $"sure.{CustomerRequests.NewToken()}@boreas.example";
        var (id, _) = await client.InviteOkAsync(ownerToken, "Süresi Dolan", email);
        await factory.WithTenantDbAsync(owner, async db =>
            await db
                .UserInvitations.Where(i => i.Id == id)
                .ExecuteUpdateAsync(s =>
                    s.SetProperty(i => i.ExpiresAt, factory.Clock.GetUtcNow().AddMinutes(-1))
                )
        );

        (await client.RowAsync(ownerToken, id))
            .GetProperty("status")
            .GetString()
            .ShouldBe("expired");
        _ = await client.InviteOkAsync(ownerToken, "Yeniden", email);
    }

    /// <summary>
    /// Review 0024 L-2: süresi dolmuş davet yenilenirken e-posta bu arada başka bir kurumun bekleyen davetine geçtiyse
    /// yeni bağlantı verilmez ("Bu e-posta kullanılamıyor."); bekleyen bir daveti yenilemek her zamanki gibi çalışır.
    /// </summary>
    [Fact]
    public async Task Renew_EmailTakenMeanwhile_Rejected()
    {
        var (owner, ownerToken, client) = await TenantAsync("Yenileme A");
        var (_, otherToken, _) = await TenantAsync("Yenileme B");
        var email = $"yenile.{CustomerRequests.NewToken()}@boreas.example";
        var (id, _) = await client.InviteOkAsync(ownerToken, "Yenilenen", email);
        var row = await client.RowAsync(ownerToken, id);
        using (var renewed = await client.RenewAsync(ownerToken, id, row.Ver()))
        {
            renewed.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        await factory.WithTenantDbAsync(owner, async db =>
            await db
                .UserInvitations.Where(i => i.Id == id)
                .ExecuteUpdateAsync(s =>
                    s.SetProperty(i => i.ExpiresAt, factory.Clock.GetUtcNow().AddMinutes(-1))
                )
        );
        _ = await client.InviteOkAsync(otherToken, "Başka Kurum", email);

        var expired = await client.RowAsync(ownerToken, id);
        using var rejected = await client.RenewAsync(ownerToken, id, expired.Ver());
        rejected.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await rejected.ReadElementAsync())
            .GetProperty("errors")
            .GetProperty("email")[0]
            .GetString()
            .ShouldBe("Bu e-posta kullanılamıyor.");
    }
}
