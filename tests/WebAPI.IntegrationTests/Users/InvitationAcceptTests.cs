using System.Net;
using System.Net.Http.Json;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Users;

/// <summary>
/// Spec 0024 — AC-2: davet sayfası oturumsuz açılır; parola kuralları; kabulde kullanıcı davetteki rolle oluşur ve giriş
/// yapmış döner; bağlantı tükenir; süresi dolmuş, geri alınmış ve yenilenmiş (eski) bağlantı aynı iletiyle reddedilir.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class InvitationAcceptTests(ApiFactory factory)
{
    private const string Password = "uzun-ve-guvenli-parola";
    private const string InvalidMessage =
        "Bu davet bağlantısı geçerli değil. Davet edenden yeni bağlantı isteyin.";

    private static Task<HttpResponseMessage> LookupAsync(HttpClient client, string? token) =>
        client.PostAsJsonAsync("/api/invitations/lookup", new { token });

    private static Task<HttpResponseMessage> AcceptAsync(
        HttpClient client,
        string? token,
        string? password = Password,
        string? confirmation = Password
    ) =>
        client.PostAsJsonAsync(
            "/api/invitations/accept",
            new
            {
                token,
                password,
                passwordConfirmation = confirmation,
            }
        );

    private async Task<(TestTenant Owner, string OwnerToken, HttpClient Client)> TenantAsync(
        string name
    )
    {
        var client = factory.CreateClient();
        var owner = await factory.AddTenantAsync(
            $"Kabul {name} {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        return (owner, await client.TokenForAsync(factory, owner), client);
    }

    [Fact]
    public async Task Accept_CreatesUserWithRole_SignsIn_LinkSpent()
    {
        var (owner, ownerToken, client) = await TenantAsync("Başarılı");
        var email = $"kabul.{CustomerRequests.NewToken()}@boreas.example";
        var (id, token) = await client.InviteOkAsync(
            ownerToken,
            "Can Öztürk",
            email,
            UserRole.Finance
        );

        using (var lookup = await LookupAsync(client, token))
        {
            lookup.StatusCode.ShouldBe(HttpStatusCode.OK, await lookup.Content.ReadAsStringAsync());
            var info = await lookup.ReadElementAsync();
            info.GetProperty("organizationName").GetString().ShouldBe(owner.OrganizationName);
            info.GetProperty("fullName").GetString().ShouldBe("Can Öztürk");
            info.GetProperty("email").GetString().ShouldBe(email);
        }

        using var accepted = await AcceptAsync(client, token);
        accepted.StatusCode.ShouldBe(HttpStatusCode.OK, await accepted.Content.ReadAsStringAsync());
        var session = (await accepted.ReadElementAsync()).GetProperty("accessToken").GetString()!;
        using (var current = await client.CurrentAsync(session))
        {
            var me = await current.ReadElementAsync();
            me.GetProperty("role").GetString().ShouldBe("finance");
            me.GetProperty("userName").GetString().ShouldBe("Can Öztürk");
            me.GetProperty("organizationName").GetString().ShouldBe(owner.OrganizationName);
        }

        using (var login = await client.LoginAsync(email, Password))
        {
            login.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var rows = await client.ListUsersOkAsync(ownerToken);
        rows.ShouldNotContain(r => r.GetProperty("id").GetGuid() == id);
        rows.Single(r => r.GetProperty("email").GetString() == email)
            .GetProperty("status")
            .GetString()
            .ShouldBe("active");

        foreach (
            var again in new[]
            {
                await LookupAsync(client, token),
                await AcceptAsync(client, token),
            }
        )
        {
            (await again.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "invitation.invalid"))
                .GetProperty("title")
                .GetString()
                .ShouldBe(InvalidMessage);
            again.Dispose();
        }

        EventLogEntry accept = null!;
        await factory.WithTenantDbAsync(owner, async db =>
            accept = await db
                .EventLog.AsNoTracking()
                .SingleAsync(e => e.Type == EventLogType.UserInvitationAccepted)
        );
        accept.RelatedEntityId.ShouldBe(id);
        accept.ToRole.ShouldBe(UserRole.Finance);
    }

    [Fact]
    public async Task Accept_InvalidPasswordOrLink_Rejected()
    {
        var (owner, ownerToken, client) = await TenantAsync("Kurallar");
        var (_, token) = await client.InviteOkAsync(
            ownerToken,
            "Kural",
            $"kural.{CustomerRequests.NewToken()}@boreas.example"
        );

        using (var shortPassword = await AcceptAsync(client, token, "kisa-parola", "kisa-parola"))
        {
            (
                await shortPassword.ShouldBeProblemAsync(
                    HttpStatusCode.BadRequest,
                    "request.validation_failed"
                )
            )
                .GetProperty("errors")
                .GetProperty("password")[0]
                .GetString()
                .ShouldBe("Parola en az 12, en çok 128 karakter olmalı.");
        }

        using (var mismatch = await AcceptAsync(client, token, Password, Password + "x"))
        {
            (
                await mismatch.ShouldBeProblemAsync(
                    HttpStatusCode.BadRequest,
                    "request.validation_failed"
                )
            )
                .GetProperty("errors")
                .GetProperty("passwordConfirmation")[0]
                .GetString()
                .ShouldBe("Parolalar eşleşmiyor.");
        }

        // Bağlantı hâlâ geçerli (hatalı denemeler tüketmez).
        using (var lookup = await LookupAsync(client, token))
        {
            lookup.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        // Süresi dolmuş, geri alınmış, yenilenmiş (eski) ve hiç olmayan bağlantı: aynı ileti.
        var (expiredId, expired) = await client.InviteOkAsync(
            ownerToken,
            "Süresi Dolan",
            $"dolan.{CustomerRequests.NewToken()}@boreas.example"
        );
        await factory.WithTenantDbAsync(owner, async db =>
            await db
                .UserInvitations.Where(i => i.Id == expiredId)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.ExpiresAt, factory.Clock.GetUtcNow()))
        );
        var (revokedId, revoked) = await client.InviteOkAsync(
            ownerToken,
            "Geri Alınan",
            $"geri.{CustomerRequests.NewToken()}@boreas.example"
        );
        using (
            var revoke = await client.RevokeAsync(
                ownerToken,
                revokedId,
                (await client.RowAsync(ownerToken, revokedId)).Ver()
            )
        )
        {
            await revoke.ShouldBeNoContentAsync();
        }

        var (renewedId, oldLink) = await client.InviteOkAsync(
            ownerToken,
            "Yenilenen",
            $"yeni.{CustomerRequests.NewToken()}@boreas.example"
        );
        using (
            var renew = await client.RenewAsync(
                ownerToken,
                renewedId,
                (await client.RowAsync(ownerToken, renewedId)).Ver()
            )
        )
        {
            renew.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        foreach (
            var link in new[]
            {
                expired,
                revoked,
                oldLink,
                "olmayan-bir-baglanti",
                "",
                new string('a', 500),
            }
        )
        {
            using var lookup = await LookupAsync(client, link);
            (await lookup.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "invitation.invalid"))
                .GetProperty("title")
                .GetString()
                .ShouldBe(InvalidMessage);
            using var accept = await AcceptAsync(client, link);
            await accept.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "invitation.invalid");
        }

        var users = 0;
        await factory.WithTenantDbAsync(owner, async db => users = await db.Users.CountAsync());
        users.ShouldBe(1);
    }

    [Fact]
    public async Task ConcurrentAccept_OneUserCreated()
    {
        var (owner, ownerToken, client) = await TenantAsync("Eşzamanlı");
        var (_, token) = await client.InviteOkAsync(
            ownerToken,
            "Eşzamanlı",
            $"es.{CustomerRequests.NewToken()}@boreas.example"
        );

        var responses = await Task.WhenAll(AcceptAsync(client, token), AcceptAsync(client, token));
        responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        foreach (var response in responses.Where(r => r.StatusCode != HttpStatusCode.OK))
        {
            await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "invitation.invalid");
        }

        var users = 0;
        await factory.WithTenantDbAsync(owner, async db => users = await db.Users.CountAsync());
        users.ShouldBe(2);
    }
}
