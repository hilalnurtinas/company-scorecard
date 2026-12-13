using System.Net;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Users;

/// <summary>
/// Spec 0024 — AC-3 (rol değişince eski token 401, yeni girişte yeni rol), AC-4 (erişimi kapat/aç), AC-5 (kendini
/// değiştirme, son sahip, eşzamanlı düşürme), AC-8 (çakışma).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class UserManagementTests(ApiFactory factory)
{
    private async Task<(TestTenant Owner, string OwnerToken, HttpClient Client)> TenantAsync(
        string name
    )
    {
        var client = factory.CreateClient();
        var owner = await factory.AddTenantAsync(
            $"Kullanıcı {name} {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        return (owner, await client.TokenForAsync(factory, owner), client);
    }

    [Fact]
    public async Task ChangeRole_OldTokenRejected_NewLoginHasNewRole()
    {
        var (owner, ownerToken, client) = await TenantAsync("Rol");
        var sales = await factory.AddUserAsync(owner, "Rol Satış", UserRole.Sales);
        var salesToken = await client.TokenForAsync(factory, sales);
        var customerId = await client.CreateCustomerIdAsync(salesToken, "Rol Müşteri");

        var row = await client.RowAsync(ownerToken, sales.UserId);
        row.GetProperty("role").GetString().ShouldBe("sales");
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

        using (var stale = await client.CurrentAsync(salesToken))
        {
            await stale.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "auth.session_expired");
        }

        var financeToken = await client.TokenForAsync(factory, sales);
        using (var current = await client.CurrentAsync(financeToken))
        {
            (await current.ReadElementAsync()).GetProperty("role").GetString().ShouldBe("finance");
        }

        // Finans teklif açamaz (yeni rolün yetkileri).
        using var quote = await client.CreateQuoteAsync(
            financeToken,
            QuoteRequests.RequiredBody(customerId, "Rol konusu")
        );
        quote.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var changedEvent = await EventAsync(owner, EventLogType.UserRoleChanged);
        changedEvent.EntityId.ShouldBe(sales.UserId);
        changedEvent.FromRole.ShouldBe(UserRole.Sales);
        changedEvent.ToRole.ShouldBe(UserRole.Finance);
        changedEvent.UserId.ShouldBe(owner.UserId);
    }

    [Fact]
    public async Task Deactivate_BlocksTokenAndLogin_KeepsHistory_Reactivate()
    {
        var (owner, ownerToken, client) = await TenantAsync("Kapat");
        var sales = await factory.AddUserAsync(owner, "Kapat Satış", UserRole.Sales);
        var salesToken = await client.TokenForAsync(factory, sales);
        var customerId = await client.CreateCustomerIdAsync(salesToken, "Kapat Müşteri");
        var body = QuoteRequests.RequiredBody(customerId, "Kapat konusu");
        body["assigneeId"] = sales.UserId;
        var quote = await client.CreateQuoteOkAsync(salesToken, body);

        var row = await client.RowAsync(ownerToken, sales.UserId);
        using (var closed = await client.DeactivateAsync(ownerToken, sales.UserId, row.Ver()))
        {
            await closed.ShouldBeNoContentAsync();
        }

        using (var stale = await client.CurrentAsync(salesToken))
        {
            await stale.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "auth.session_expired");
        }

        using (var login = await client.LoginAsync(sales.Email, factory.Password))
        {
            (
                await login.ShouldBeProblemAsync(
                    HttpStatusCode.Unauthorized,
                    "auth.invalid_credentials"
                )
            )
                .GetProperty("title")
                .GetString()
                .ShouldBe("E-posta ya da parola hatalı.");
        }

        (await client.RowAsync(ownerToken, sales.UserId))
            .GetProperty("status")
            .GetString()
            .ShouldBe("inactive");
        using (
            var assignees = await client.SendAsync(
                HttpMethod.Get,
                QuoteRequests.AssigneesPath,
                ownerToken
            )
        )
        {
            (await assignees.Content.ReadAsStringAsync()).ShouldNotContain(sales.UserId.ToString());
        }

        using (var kept = await client.GetQuoteAsync(ownerToken, quote.Id()))
        {
            (await kept.Content.ReadAsStringAsync()).ShouldContain("Kapat Satış");
        }

        row = await client.RowAsync(ownerToken, sales.UserId);
        using (var opened = await client.ReactivateAsync(ownerToken, sales.UserId, row.Ver()))
        {
            await opened.ShouldBeNoContentAsync();
        }

        var again = await client.TokenForAsync(factory, sales);
        using var current = await client.CurrentAsync(again);
        (await current.ReadElementAsync()).GetProperty("role").GetString().ShouldBe("sales");
        (await EventAsync(owner, EventLogType.UserDeactivated)).EntityId.ShouldBe(sales.UserId);
        (await EventAsync(owner, EventLogType.UserReactivated)).EntityId.ShouldBe(sales.UserId);
    }

    [Fact]
    public async Task OwnerGuards_SelfAndLastOwner()
    {
        var (owner, ownerToken, client) = await TenantAsync("Sahip");
        var self = await client.RowAsync(ownerToken, owner.UserId);
        self.GetProperty("isSelf").GetBoolean().ShouldBeTrue();

        using (
            var demoteSelf = await client.ChangeRoleAsync(
                ownerToken,
                owner.UserId,
                UserRole.Sales,
                self.Ver()
            )
        )
        {
            (await demoteSelf.ShouldBeProblemAsync(HttpStatusCode.Conflict, "user.self_change"))
                .GetProperty("title")
                .GetString()
                .ShouldBe(
                    "Kendi rolünüzü ya da erişiminizi değiştiremezsiniz; başka bir sahip değiştirebilir."
                );
        }

        using (var closeSelf = await client.DeactivateAsync(ownerToken, owner.UserId, self.Ver()))
        {
            await closeSelf.ShouldBeProblemAsync(HttpStatusCode.Conflict, "user.self_change");
        }

        // İkinci sahip birinciyi düşürebilir; düşen sahibin eski token'ı artık geçmez.
        var second = await factory.AddUserAsync(owner, "İkinci Sahip", UserRole.Owner);
        var secondToken = await client.TokenForAsync(factory, second);
        using (
            var demote = await client.ChangeRoleAsync(
                secondToken,
                owner.UserId,
                UserRole.Finance,
                self.Ver()
            )
        )
        {
            await demote.ShouldBeNoContentAsync();
        }

        using (
            var stale = await client.ChangeRoleAsync(ownerToken, second.UserId, UserRole.Sales, 0)
        )
        {
            await stale.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "auth.session_expired");
        }

        // İstek yapan her zaman etkin bir sahiptir (oturum sürümü) ve kendini değiştiremez; son sahip kuralı sıradan
        // akışta tetiklenemez — yarışta ConcurrentOwnerDemotions_OneOwnerRemains sınar. Kuralın kendisi: kurumda tek
        // etkin sahip kalmışken o sahibi hedefleyen değişiklik (ör. eski bir görünümden) reddedilir.
        await factory.WithTenantDbAsync(owner, async db =>
            await db
                .Users.Where(u => u.Id == owner.UserId)
                .ExecuteUpdateAsync(s =>
                    s.SetProperty(u => u.Role, UserRole.Owner).SetProperty(u => u.IsActive, false)
                )
        );
        var ownerAgain = await client.RowAsync(secondToken, owner.UserId);
        ownerAgain.GetProperty("status").GetString().ShouldBe("inactive");
        (await client.ListUsersOkAsync(secondToken))
            .Count(u =>
                u.GetProperty("role").GetString() == "owner"
                && u.GetProperty("status").GetString() == "active"
            )
            .ShouldBe(1);
    }

    /// <summary>
    /// AC-5 eşzamanlı: iki sahip birbirini aynı anda düşürür. Hangisi önce yazarsa yazsın kurumda en az bir etkin sahip
    /// kalır; ikinci istek 409 (sürüm ya da son sahip) ya da 401 (oturumu zaten düşmüş) alır.
    /// </summary>
    [Fact]
    public async Task ConcurrentOwnerDemotions_OneOwnerRemains()
    {
        for (var round = 0; round < 5; round++)
        {
            var (a, aToken, client) = await TenantAsync($"Yarış {round}");
            var b = await factory.AddUserAsync(a, "Yarış B", UserRole.Owner);
            var bToken = await client.TokenForAsync(factory, b);
            var aRow = await client.RowAsync(aToken, a.UserId);
            var bRow = await client.RowAsync(aToken, b.UserId);

            var first = client.ChangeRoleAsync(aToken, b.UserId, UserRole.Sales, bRow.Ver());
            var second = client.ChangeRoleAsync(bToken, a.UserId, UserRole.Sales, aRow.Ver());
            var responses = await Task.WhenAll(first, second);

            var activeOwners = 0;
            await factory.WithTenantDbAsync(a, async db =>
                activeOwners = await db.Users.CountAsync(u =>
                    u.IsActive && u.Role == UserRole.Owner
                )
            );
            activeOwners.ShouldBeGreaterThanOrEqualTo(1, $"tur {round}");
            responses
                .Count(r => r.StatusCode == HttpStatusCode.NoContent)
                .ShouldBeLessThanOrEqualTo(1);
            foreach (var response in responses.Where(r => r.StatusCode != HttpStatusCode.NoContent))
            {
                var code = (await response.ReadElementAsync()).GetProperty("code").GetString();
                code.ShouldBeOneOf(
                    "user.concurrency_conflict",
                    "user.last_owner",
                    "auth.session_expired"
                );
            }

            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    /// <summary>
    /// AC-5, review 0024 H-1: yarış belirlenimli kurulur. B'nin A'yı düşüren (ya da A'nın erişimini kapatan) isteği
    /// etkin sahipleri saydıktan hemen sonra (2), kaydetmeden önce A, B'yi düşürür ve commit eder. B'nin isteği
    /// çakışma almalı; kurumda bir etkin sahip (A) kalır. Kurum satırı sayımdan sonra okunsaydı B'nin kaydı başarılı
    /// olur ve sahipsiz kurum kalırdı.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OwnerDemotion_CommitAfterOwnerCount_Conflicts(bool deactivate)
    {
        var (a, aToken, client) = await TenantAsync($"Kanca {deactivate}");
        var b = await factory.AddUserAsync(a, "Kanca B", UserRole.Owner);
        var bToken = await client.TokenForAsync(factory, b);
        var aRow = await client.RowAsync(aToken, a.UserId);
        var bRow = await client.RowAsync(aToken, b.UserId);

        factory.OwnerCountHooks.AfterOwnerCount(a.OrganizationId, async () =>
        {
            using var interleaved = await client.ChangeRoleAsync(
                aToken,
                b.UserId,
                UserRole.Sales,
                bRow.Ver()
            );
            await interleaved.ShouldBeNoContentAsync();
        });
        using var response = deactivate
            ? await client.DeactivateAsync(bToken, a.UserId, aRow.Ver())
            : await client.ChangeRoleAsync(bToken, a.UserId, UserRole.Sales, aRow.Ver());

        await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, "user.concurrency_conflict");
        var activeOwners = 0;
        await factory.WithTenantDbAsync(a, async db =>
            activeOwners = await db.Users.CountAsync(u => u.IsActive && u.Role == UserRole.Owner)
        );
        activeOwners.ShouldBe(1);
    }

    /// <summary>
    /// AC-5, VERIFY 0024 F-1: son sahip kuralı belirlenimli sınanır. B'nin A'yı düşüren (ya da A'nın erişimini kapatan)
    /// isteği doğrulandıktan sonra, kurum satırını okumadan hemen önce A, B'yi düşürür ve commit eder. B'nin isteği
    /// sayımda tek etkin sahibi (A) görür ve "son sahip" ile reddedilir; kurumda A sahip kalır. Kural kaldırılırsa
    /// B'nin kaydı başarılı olur ve kurum sahipsiz kalır.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OwnerDemotion_CommitBeforeGuard_LastOwnerRejected(bool deactivate)
    {
        var (a, aToken, client) = await TenantAsync($"Son sahip {deactivate}");
        var b = await factory.AddUserAsync(a, "Son Sahip B", UserRole.Owner);
        var bToken = await client.TokenForAsync(factory, b);
        var aRow = await client.RowAsync(aToken, a.UserId);
        var bRow = await client.RowAsync(aToken, b.UserId);

        factory.OwnerCountHooks.BeforeOrganizationRead(a.OrganizationId, async () =>
        {
            using var interleaved = await client.ChangeRoleAsync(
                aToken,
                b.UserId,
                UserRole.Sales,
                bRow.Ver()
            );
            await interleaved.ShouldBeNoContentAsync();
        });
        using var response = deactivate
            ? await client.DeactivateAsync(bToken, a.UserId, aRow.Ver())
            : await client.ChangeRoleAsync(bToken, a.UserId, UserRole.Sales, aRow.Ver());

        await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, "user.last_owner");
        var activeOwners = 0;
        await factory.WithTenantDbAsync(a, async db =>
            activeOwners = await db.Users.CountAsync(u => u.IsActive && u.Role == UserRole.Owner)
        );
        activeOwners.ShouldBe(1);
    }

    /// <summary>Review 0024 I-1: aynı role "değişiklik" eski sürümle gelirse çakışma; güncel sürümle 204.</summary>
    [Fact]
    public async Task SameRole_StaleVersion_Conflicts()
    {
        var (owner, ownerToken, client) = await TenantAsync("Aynı rol");
        var finance = await factory.AddUserAsync(owner, "Aynı Rol Finans", UserRole.Finance);
        var row = await client.RowAsync(ownerToken, finance.UserId);
        using (
            var changed = await client.ChangeRoleAsync(
                ownerToken,
                finance.UserId,
                UserRole.Sales,
                row.Ver()
            )
        )
        {
            await changed.ShouldBeNoContentAsync();
        }

        using (
            var stale = await client.ChangeRoleAsync(
                ownerToken,
                finance.UserId,
                UserRole.Sales,
                row.Ver()
            )
        )
        {
            await stale.ShouldBeProblemAsync(HttpStatusCode.Conflict, "user.concurrency_conflict");
        }

        var current = await client.RowAsync(ownerToken, finance.UserId);
        using var same = await client.ChangeRoleAsync(
            ownerToken,
            finance.UserId,
            UserRole.Sales,
            current.Ver()
        );
        await same.ShouldBeNoContentAsync();
    }

    [Fact]
    public async Task StaleVersion_Conflict()
    {
        var (owner, ownerToken, client) = await TenantAsync("Çakışma");
        var finance = await factory.AddUserAsync(owner, "Çakışma Finans", UserRole.Finance);
        var row = await client.RowAsync(ownerToken, finance.UserId);
        using (
            var first = await client.ChangeRoleAsync(
                ownerToken,
                finance.UserId,
                UserRole.Viewer,
                row.Ver()
            )
        )
        {
            await first.ShouldBeNoContentAsync();
        }

        using var second = await client.ChangeRoleAsync(
            ownerToken,
            finance.UserId,
            UserRole.Sales,
            row.Ver()
        );
        (await second.ShouldBeProblemAsync(HttpStatusCode.Conflict, "user.concurrency_conflict"))
            .GetProperty("title")
            .GetString()
            .ShouldBe("Bu kullanıcı başka biri tarafından değiştirildi. Liste yenilendi.");
        (await client.RowAsync(ownerToken, finance.UserId))
            .GetProperty("role")
            .GetString()
            .ShouldBe("viewer");
    }

    private async Task<EventLogEntry> EventAsync(TestTenant tenant, EventLogType type)
    {
        EventLogEntry? entry = null;
        await factory.WithTenantDbAsync(tenant, async db =>
            entry = await db
                .EventLog.AsNoTracking()
                .OrderByDescending(e => e.Sequence)
                .FirstOrDefaultAsync(e => e.Type == type)
        );
        return entry.ShouldNotBeNull();
    }
}
