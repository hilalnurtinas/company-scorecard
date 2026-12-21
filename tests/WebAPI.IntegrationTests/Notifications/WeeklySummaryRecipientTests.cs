using System.Text.Json;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using CompanyScorecard.WebAPI.IntegrationTests.Users;
using static CompanyScorecard.WebAPI.IntegrationTests.Notifications.WeeklySummaryRequests;

namespace CompanyScorecard.WebAPI.IntegrationTests.Notifications;

/// <summary>
/// Spec 0038 — AC-3, AC-8 (tek alıcı), AC-9 (Req 2, 13): varsayılanla yalnız Sahip alır; özeti açan Finans alır, kapatan
/// Sahip almaz; erişimi kapatılmış kullanıcı ve bekleyen davet almaz; rol değişikliği açıkça seçilmiş tercihi
/// değiştirmez; her e-postada tek alıcı ve başka kullanıcının adı/adresi yok; iki kurumun e-postaları yalnız kendi
/// verisini taşır.
/// </summary>
[Collection(WeeklySummaryCollection.Name)]
[Trait("Category", "Integration")]
public sealed class WeeklySummaryRecipientTests(WeeklySummaryFixture fixture)
{
    private ApiFactory Factory => fixture.Factory;

    [Fact]
    public async Task WeeklySummary_Recipients_DefaultsAndPreferences()
    {
        using var client = Factory.CreateClient();
        var (owner, ownerToken, customer) = await SeededAsync(client, "Alıcılar");
        var silentOwner = await Factory.AddUserAsync(owner, "İkinci Sahip", UserRole.Owner);
        var finance = await Factory.AddUserAsync(owner, "Finans Açık", UserRole.Finance);
        // VERIFY 0038 F-2: tercih seçmemiş Finans varsayılanla almaz.
        var financeDefault = await Factory.AddUserAsync(
            owner,
            "Finans Varsayılan",
            UserRole.Finance
        );
        var sales = await Factory.AddUserAsync(owner, "Satış Varsayılan", UserRole.Sales);
        var viewer = await Factory.AddUserAsync(owner, "İzleyici Varsayılan", UserRole.Viewer);
        _ = await client.SetPreferenceOkAsync(
            await client.TokenForAsync(Factory, silentOwner),
            false
        );
        _ = await client.SetPreferenceOkAsync(await client.TokenForAsync(Factory, finance), true);

        await Factory.RunAsync(WeeklySummaryFixture.Now);

        Factory.Mail.SingleTo(owner.Email);
        Factory.Mail.SingleTo(finance.Email);
        Factory.Mail.To(silentOwner.Email).ShouldBeEmpty();
        Factory.Mail.To(financeDefault.Email).ShouldBeEmpty();
        Factory.Mail.To(sales.Email).ShouldBeEmpty();
        Factory.Mail.To(viewer.Email).ShouldBeEmpty();
        (await Factory.DispatchesAsync(owner))
            .Select(d => d.UserId)
            .Order()
            .ShouldBe(new[] { owner.UserId, finance.UserId }.Order());
        _ = (ownerToken, customer);
    }

    [Fact]
    public async Task WeeklySummary_DeactivatedAndInvited_Excluded()
    {
        using var client = Factory.CreateClient();
        var (owner, ownerToken, _) = await SeededAsync(client, "Kapalı Davetli");
        var closed = await Factory.AddUserAsync(owner, "Kapatılan Sahip", UserRole.Owner);
        var row = await client.RowAsync(ownerToken, closed.UserId);
        using (var response = await client.DeactivateAsync(ownerToken, closed.UserId, row.Ver()))
        {
            await response.ShouldBeNoContentAsync();
        }

        var invitedEmail = $"davetli{CustomerRequests.NewToken()}@x-test.example";
        _ = await client.InviteOkAsync(ownerToken, "Bekleyen Sahip", invitedEmail, UserRole.Owner);

        await Factory.RunAsync(WeeklySummaryFixture.Now);

        Factory.Mail.SingleTo(owner.Email);
        Factory.Mail.To(closed.Email).ShouldBeEmpty();
        Factory.Mail.To(invitedEmail).ShouldBeEmpty();
        (await Factory.DispatchesAsync(owner)).Select(d => d.UserId).ShouldBe([owner.UserId]);
    }

    [Fact]
    public async Task WeeklySummary_RoleChange_KeepsExplicitPreference()
    {
        using var client = Factory.CreateClient();
        var (owner, ownerToken, _) = await SeededAsync(client, "Rol Değişimi");
        var chose = await Factory.AddUserAsync(owner, "Açıkça Seçen Sahip", UserRole.Owner);
        var defaulted = await Factory.AddUserAsync(owner, "Varsayılan Sahip", UserRole.Owner);
        var declined = await Factory.AddUserAsync(owner, "Kapatan Finans", UserRole.Finance);
        _ = await client.SetPreferenceOkAsync(await client.TokenForAsync(Factory, chose), true);
        _ = await client.SetPreferenceOkAsync(await client.TokenForAsync(Factory, declined), false);

        await ChangeRoleAsync(client, ownerToken, chose, UserRole.Sales);
        await ChangeRoleAsync(client, ownerToken, defaulted, UserRole.Sales);
        await ChangeRoleAsync(client, ownerToken, declined, UserRole.Owner);

        await Factory.RunAsync(WeeklySummaryFixture.Now);

        Factory.Mail.SingleTo(owner.Email);
        Factory.Mail.SingleTo(chose.Email);
        Factory.Mail.To(defaulted.Email).ShouldBeEmpty();
        Factory.Mail.To(declined.Email).ShouldBeEmpty();
        var preferences = await Factory.PreferencesAsync(owner);
        preferences.Single(p => p.UserId == chose.UserId).Enabled.ShouldBeTrue();
        preferences.Single(p => p.UserId == declined.UserId).Enabled.ShouldBeFalse();
        preferences.ShouldNotContain(p => p.UserId == defaulted.UserId);
    }

    [Fact]
    public async Task WeeklySummary_SingleRecipient()
    {
        using var client = Factory.CreateClient();
        var (owner, _, _) = await SeededAsync(client, "Tek Alıcı");
        var finance = await Factory.AddUserAsync(owner, "Finans İkinci Alıcı", UserRole.Finance);
        _ = await client.SetPreferenceOkAsync(await client.TokenForAsync(Factory, finance), true);

        await Factory.RunAsync(WeeklySummaryFixture.Now);

        var toOwner = Factory.Mail.SingleTo(owner.Email);
        var toFinance = Factory.Mail.SingleTo(finance.Email);
        toOwner.To.ShouldBe(owner.Email);
        toFinance.To.ShouldBe(finance.Email);
        foreach (var mail in new[] { toOwner, toFinance })
        {
            foreach (var person in new[] { owner, finance })
            {
                mail.HtmlBody.ShouldNotContain(person.Email, Case.Insensitive);
                mail.TextBody.ShouldNotContain(person.Email, Case.Insensitive);
                mail.HtmlBody.ShouldNotContain(person.UserName);
                mail.TextBody.ShouldNotContain(person.UserName);
                mail.Subject.ShouldNotContain(person.Email, Case.Insensitive);
            }
        }

        // Kapatma bağlantıları kişiye özeldir.
        toOwner.UnsubscribeToken().ShouldNotBe(toFinance.UnsubscribeToken());
    }

    [Fact]
    public async Task WeeklySummary_TwoTenants_Isolated()
    {
        using var client = Factory.CreateClient();
        var a = await IsolatedAsync(client, "Yalıtım A", "1.111", "3.333,00");
        var b = await IsolatedAsync(client, "Yalıtım B", "2.222", "4.444,00");

        await Factory.RunAsync(WeeklySummaryFixture.Now);

        var mailA = Factory.Mail.SingleTo(a.Owner.Email);
        var mailB = Factory.Mail.SingleTo(b.Owner.Email);
        foreach (var body in new[] { mailA.VisibleText(), mailA.PlainText() })
        {
            body.ShouldContain(a.CustomerTitle);
            body.ShouldContain(a.Owner.OrganizationName);
            body.ShouldContain("₺1.111");
            body.ShouldContain("₺3.333");
            body.ShouldNotContain(b.CustomerTitle);
            body.ShouldNotContain(b.Owner.OrganizationName);
            body.ShouldNotContain("₺2.222");
            body.ShouldNotContain("₺4.444");
        }

        foreach (var body in new[] { mailB.VisibleText(), mailB.PlainText() })
        {
            body.ShouldContain(b.CustomerTitle);
            body.ShouldContain("₺2.222");
            body.ShouldContain("₺4.444");
            body.ShouldNotContain(a.CustomerTitle);
            body.ShouldNotContain(a.Owner.OrganizationName);
            body.ShouldNotContain("₺1.111");
            body.ShouldNotContain("₺3.333");
        }

        (await Factory.DispatchesAsync(a.Owner)).ShouldAllBe(d =>
            d.OrganizationId == a.Owner.OrganizationId
        );
        (await Factory.DispatchesAsync(b.Owner)).ShouldAllBe(d =>
            d.OrganizationId == b.Owner.OrganizationId
        );
    }

    /// <summary>Özet alacak kadar veri: bir açık teklif.</summary>
    private async Task<(TestTenant Owner, string Token, Guid Customer)> SeededAsync(
        HttpClient client,
        string name
    )
    {
        var (owner, token, customer) = await client.SummaryTenantAsync(Factory, name);
        _ = await client.SentAsync(token, customer, "Açık", new(2026, 12, 1), new(2026, 12, 1));
        return (owner, token, customer);
    }

    /// <summary>Kurum: GECİKTİ bir satır (Ekim, <paramref name="overdue"/>) ve bir açık teklif.</summary>
    private async Task<(TestTenant Owner, string CustomerTitle)> IsolatedAsync(
        HttpClient client,
        string name,
        string overdue,
        string open
    )
    {
        var (owner, token, customer) = await client.SummaryTenantAsync(Factory, name);
        _ = await client.WonJobAsync(
            token,
            customer,
            "Geciken",
            new DateOnly(2026, 10, 5),
            overdue,
            1,
            "2026-10"
        );
        _ = await client.SentAsync(
            token,
            customer,
            "Açık",
            new(2026, 12, 1),
            new(2026, 12, 1),
            open
        );
        var title = (await client.GetCustomerOkAsync(token, customer))
            .GetProperty("title")
            .GetString()!;
        return (owner, title);
    }

    private static async Task ChangeRoleAsync(
        HttpClient client,
        string ownerToken,
        TestTenant user,
        UserRole role
    )
    {
        JsonElement row = await client.RowAsync(ownerToken, user.UserId);
        using var response = await client.ChangeRoleAsync(ownerToken, user.UserId, role, row.Ver());
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync());
    }
}
