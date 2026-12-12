using System.Net;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Users;

/// <summary>
/// Spec 0024 — AC-6 (Satış, Finans, Görüntüleyici 403; oturumsuz 401; başka kurumun kullanıcısı ve daveti 404 ve
/// listede yok) ve AC-7 (olaylarda ve loglarda e-posta, ad ve bağlantı yok).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class UserAccessTests(ApiFactory factory)
{
    [Fact]
    public async Task NonOwnersForbidden_AnonymousUnauthorized()
    {
        using var client = factory.CreateClient();
        var owner = await factory.AddTenantAsync(
            $"Erişim {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        var ownerToken = await client.TokenForAsync(factory, owner);
        var (invitationId, _) = await client.InviteOkAsync(
            ownerToken,
            "Erişim Davet",
            $"erisim.{CustomerRequests.NewToken()}@boreas.example"
        );

        async Task ExpectAsync(string? token, HttpStatusCode status, string code)
        {
            var calls = new Func<Task<HttpResponseMessage>>[]
            {
                () => client.ListUsersAsync(token),
                () =>
                    client.InviteAsync(
                        token,
                        "X",
                        $"x.{CustomerRequests.NewToken()}@boreas.example"
                    ),
                () => client.RenewAsync(token, invitationId, 1),
                () => client.RevokeAsync(token, invitationId, 1),
                () => client.ChangeRoleAsync(token, owner.UserId, UserRole.Viewer, 1),
                () => client.DeactivateAsync(token, owner.UserId, 1),
                () => client.ReactivateAsync(token, owner.UserId, 1),
            };
            foreach (var call in calls)
            {
                using var response = await call();
                await response.ShouldBeProblemAsync(status, code);
            }
        }

        foreach (var role in new[] { UserRole.Sales, UserRole.Finance, UserRole.Viewer })
        {
            var user = await factory.AddUserAsync(owner, $"Erişim {role}", role);
            await ExpectAsync(
                await client.TokenForAsync(factory, user),
                HttpStatusCode.Forbidden,
                "auth.forbidden"
            );
        }

        await ExpectAsync(null, HttpStatusCode.Unauthorized, "auth.unauthenticated");
        (await client.RowAsync(ownerToken, owner.UserId))
            .GetProperty("role")
            .GetString()
            .ShouldBe("owner");
    }

    [Fact]
    public async Task OtherTenantUsersAndInvitations_NotFound_NotListed()
    {
        using var client = factory.CreateClient();
        var a = await factory.AddTenantAsync(
            $"İzolasyon A {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        var b = await factory.AddTenantAsync(
            $"İzolasyon B {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        var aToken = await client.TokenForAsync(factory, a);
        var bToken = await client.TokenForAsync(factory, b);
        var bSales = await factory.AddUserAsync(b, "B Satış", UserRole.Sales);
        var (bInvitation, _) = await client.InviteOkAsync(
            bToken,
            "B Davet",
            $"bdavet.{CustomerRequests.NewToken()}@boreas.example"
        );
        var bRow = await client.RowAsync(bToken, bSales.UserId);
        var bInvitationRow = await client.RowAsync(bToken, bInvitation);

        var aList = await client.ListUsersOkAsync(aToken);
        aList.ShouldNotContain(r => r.GetProperty("id").GetGuid() == bSales.UserId);
        aList.ShouldNotContain(r => r.GetProperty("id").GetGuid() == bInvitation);
        aList.ShouldNotContain(r => r.GetProperty("id").GetGuid() == b.UserId);

        foreach (
            var call in new Func<Task<HttpResponseMessage>>[]
            {
                () => client.ChangeRoleAsync(aToken, bSales.UserId, UserRole.Viewer, bRow.Ver()),
                () => client.DeactivateAsync(aToken, bSales.UserId, bRow.Ver()),
                () => client.ReactivateAsync(aToken, bSales.UserId, bRow.Ver()),
                () => client.RenewAsync(aToken, bInvitation, bInvitationRow.Ver()),
                () => client.RevokeAsync(aToken, bInvitation, bInvitationRow.Ver()),
            }
        )
        {
            using var response = await call();
            await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        }

        (await client.RowAsync(bToken, bSales.UserId))
            .GetProperty("role")
            .GetString()
            .ShouldBe("sales");
        (await client.RowAsync(bToken, bInvitation))
            .GetProperty("status")
            .GetString()
            .ShouldBe("pending");
    }

    [Fact]
    public async Task Events_NoPersonalDataOrLink()
    {
        using var client = factory.CreateClient();
        var marker = CustomerRequests.NewToken();
        var owner = await factory.AddTenantAsync($"KVKK {marker}", UserRole.Owner);
        var ownerToken = await client.TokenForAsync(factory, owner);
        var email = $"gizli.{marker}@boreas.example";
        var (id, token) = await client.InviteOkAsync(ownerToken, $"Gizli Ad {marker}", email);
        var row = await client.RowAsync(ownerToken, id);
        using (var renewed = await client.RenewAsync(ownerToken, id, row.Ver()))
        {
            renewed.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var sales = await factory.AddUserAsync(owner, $"Satış {marker}", UserRole.Sales);
        var salesRow = await client.RowAsync(ownerToken, sales.UserId);
        using (
            var changed = await client.ChangeRoleAsync(
                ownerToken,
                sales.UserId,
                UserRole.Viewer,
                salesRow.Ver()
            )
        )
        {
            await changed.ShouldBeNoContentAsync();
        }

        EventLogEntry[] events = [];
        await factory.WithTenantDbAsync(owner, async db =>
            events = await db
                .EventLog.AsNoTracking()
                .Where(e => e.EntityType == "user" || e.EntityType == "user_invitation")
                .ToArrayAsync()
        );
        events.Length.ShouldBe(3);
        foreach (var entry in events)
        {
            var strings = typeof(EventLogEntry)
                .GetProperties()
                .Where(p => p.PropertyType == typeof(string))
                .Select(p => (string?)p.GetValue(entry) ?? string.Empty);
            strings.ShouldAllBe(v => !v.Contains(marker, StringComparison.Ordinal));
        }

        factory.CapturedLogs.ShouldAllBe(line =>
            !line.Contains(marker, StringComparison.Ordinal)
            && !line.Contains(token, StringComparison.Ordinal)
        );
    }
}
