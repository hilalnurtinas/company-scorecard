using System.Data.Common;
using CompanyScorecard.Domain.Notifications;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using Microsoft.EntityFrameworkCore;
using static CompanyScorecard.WebAPI.IntegrationTests.Notifications.WeeklySummaryRequests;

namespace CompanyScorecard.WebAPI.IntegrationTests.Notifications;

/// <summary>
/// Spec 0038 — AC-7, AC-8 (Req 12; plan R2, R3): aynı hafta için iki kez (eşzamanlı dahil) tetiklenen hazırlama aynı
/// kişiye tek e-posta gönderir; posta sunucusu ilk denemede hata verirse 09:00'da yeniden denenir; 3 başarısız denemeden
/// sonra o hafta başka deneme yok; başarısız alıcı diğerlerini durdurmaz; gönderim kaydında adres, ad ve içerik yok;
/// loglar adres ve tutar içermez.
/// </summary>
[Collection(WeeklySummaryCollection.Name)]
[Trait("Category", "Integration")]
public sealed class WeeklySummaryDispatchTests(WeeklySummaryFixture fixture)
{
    private ApiFactory Factory => fixture.Factory;

    [Fact]
    public async Task WeeklySummary_Concurrent_OneMail()
    {
        using var client = Factory.CreateClient();
        var (owner, finance) = await TenantWithFinanceAsync(client, "Eşzamanlı");
        var monday = LocalIstanbul(2026, 12, 28);

        await Task.WhenAll(
            Factory.RunAsync(monday),
            Factory.RunAsync(monday),
            Factory.RunAsync(monday.AddSeconds(1))
        );
        await Factory.RunAsync(monday.AddMinutes(5));

        Factory.Mail.To(owner.Email).Count.ShouldBe(1);
        Factory.Mail.To(finance.Email).Count.ShouldBe(1);
        var rows = await Factory.DispatchesAsync(owner);
        rows.Count.ShouldBe(2);
        rows.ShouldAllBe(d =>
            d.Status == WeeklySummaryDispatchStatus.Sent
            && d.Attempts == 1
            && d.WeekStart == new DateOnly(2026, 12, 28)
        );
    }

    /// <summary>
    /// Review 0038 L-1: iki çalıştırma da kayıtları (boş) okuduktan sonra buluşur ve birlikte alır; benzersiz anahtar
    /// yalnız birine izin verir.
    /// </summary>
    [Fact]
    public async Task WeeklySummary_ConcurrentClaimAfterListing_OneMail()
    {
        using var client = Factory.CreateClient();
        var (owner, finance) = await TenantWithFinanceAsync(client, "Bariyerli Alma");
        var monday = LocalIstanbul(2026, 12, 28);
        Factory.WeeklySummaryHooks.RendezvousAfterListDispatches(owner.OrganizationId, parties: 2);

        await Task.WhenAll(Factory.RunAsync(monday), Factory.RunAsync(monday));

        Factory.WeeklySummaryHooks.AllArrived(owner.OrganizationId).ShouldBeTrue();
        Factory.Mail.To(owner.Email).Count.ShouldBe(1);
        Factory.Mail.To(finance.Email).Count.ShouldBe(1);
        var rows = await Factory.DispatchesAsync(owner);
        rows.Count.ShouldBe(2);
        rows.ShouldAllBe(d => d.Status == WeeklySummaryDispatchStatus.Sent && d.Attempts == 1);
    }

    /// <summary>
    /// Review 0038 L-1: "gönderiliyor"da kalmış (süreci ölmüş, 15 dakikadan eski) kaydı iki süreç aynı anda yeniden
    /// almaya çalışır; ikisi de kaydı yeniden alınabilir görür, iyimser kilit yalnız birine izin verir.
    /// </summary>
    [Fact]
    public async Task WeeklySummary_ConcurrentStaleSendingReclaim_OneMail()
    {
        using var client = Factory.CreateClient();
        var (owner, _) = await TenantWithFinanceAsync(client, "Bayat Yeniden Alma", finance: false);
        var monday = LocalIstanbul(2026, 12, 28);
        await Factory.WithTenantDbAsync(owner, async db =>
        {
            db.WeeklySummaryDispatches.Add(
                WeeklySummaryDispatch.Start(
                    owner.OrganizationId,
                    new SummaryWeek(new DateOnly(2026, 12, 28)),
                    owner.UserId,
                    monday.ToUniversalTime()
                )
            );
            await db.SaveChangesAsync();
        });
        Factory.WeeklySummaryHooks.RendezvousAfterListDispatches(owner.OrganizationId, parties: 2);
        var reclaim = monday.AddMinutes(16);

        await Task.WhenAll(Factory.RunAsync(reclaim), Factory.RunAsync(reclaim));

        Factory.WeeklySummaryHooks.AllArrived(owner.OrganizationId).ShouldBeTrue();
        Factory.Mail.To(owner.Email).Count.ShouldBe(1);
        var row = (await Factory.DispatchesAsync(owner)).Single();
        row.Status.ShouldBe(WeeklySummaryDispatchStatus.Sent);
        row.Attempts.ShouldBe(2);
    }

    [Fact]
    public async Task WeeklySummary_Retry_HourlyMax3()
    {
        using var client = Factory.CreateClient();
        var (recovers, _) = await TenantWithFinanceAsync(client, "Yeniden Deneme", finance: false);
        var (neverRecovers, _) = await TenantWithFinanceAsync(client, "Üç Deneme", finance: false);
        Factory.Mail.FailFor(recovers.Email, times: 1);
        Factory.Mail.FailFor(neverRecovers.Email);

        await Factory.RunAsync(LocalIstanbul(2026, 12, 21, 8, 0));
        Factory.Mail.To(recovers.Email).ShouldBeEmpty();
        (await Single(recovers)).ShouldBe((WeeklySummaryDispatchStatus.Failed, 1));

        // Bir saat dolmadan yeniden denenmez.
        await Factory.RunAsync(LocalIstanbul(2026, 12, 21, 8, 30));
        Factory.Mail.To(recovers.Email).ShouldBeEmpty();
        (await Single(recovers)).ShouldBe((WeeklySummaryDispatchStatus.Failed, 1));

        // 09:00'da yeniden denenir ve başarılı olur; e-posta hazırlama saatini yazar.
        await Factory.RunAsync(LocalIstanbul(2026, 12, 21, 9, 0));
        var mail = Factory.Mail.SingleTo(recovers.Email);
        mail.VisibleText().ShouldContain("21 Aralık 2026 09:00 itibarıyla");
        (await Single(recovers)).ShouldBe((WeeklySummaryDispatchStatus.Sent, 2));

        // Hiç düzelmeyen: 08:00, 09:00, 10:00 — sonra o hafta başka deneme yok.
        await Factory.RunAsync(LocalIstanbul(2026, 12, 21, 10, 0));
        (await Single(neverRecovers)).ShouldBe((WeeklySummaryDispatchStatus.Failed, 3));
        await Factory.RunAsync(LocalIstanbul(2026, 12, 21, 11, 0));
        await Factory.RunAsync(LocalIstanbul(2026, 12, 21, 11, 59));
        (await Single(neverRecovers)).ShouldBe((WeeklySummaryDispatchStatus.Failed, 3));
        Factory.Mail.To(neverRecovers.Email).ShouldBeEmpty();
        Factory.Mail.SingleTo(recovers.Email);
    }

    [Fact]
    public async Task WeeklySummary_OneFailure_OthersSent()
    {
        using var client = Factory.CreateClient();
        var (owner, finance) = await TenantWithFinanceAsync(client, "Bir Hata");
        Factory.Mail.FailFor(owner.Email);

        await Factory.RunAsync(WeeklySummaryFixture.Now);

        Factory.Mail.To(owner.Email).ShouldBeEmpty();
        Factory.Mail.SingleTo(finance.Email);
        var rows = await Factory.DispatchesAsync(owner);
        rows.Single(d => d.UserId == owner.UserId)
            .Status.ShouldBe(WeeklySummaryDispatchStatus.Failed);
        rows.Single(d => d.UserId == finance.UserId)
            .Status.ShouldBe(WeeklySummaryDispatchStatus.Sent);
    }

    /// <summary>
    /// Review 0038 L-3: e-posta gittikten sonra sonucun kaydı veritabanı hatasıyla düşerse çalıştırma durmaz, kalan
    /// alıcılara gönderilir; hata yalnız kimliklerle loglanır (adres ve hata iletisi yok).
    /// </summary>
    [Fact]
    public async Task WeeklySummary_SaveAfterSendFails_OthersStillSent()
    {
        using var client = Factory.CreateClient();
        var (owner, finance) = await TenantWithFinanceAsync(client, "Kayıt Hatası");
        Factory.WeeklySummaryHooks.FailFirstSentSave(owner.OrganizationId);
        var before = Factory.CapturedLogs.Count;

        await Factory.RunAsync(WeeklySummaryFixture.Now);

        Factory.Mail.SingleTo(owner.Email);
        Factory.Mail.SingleTo(finance.Email);
        var logs = Factory.CapturedLogs.Skip(before).ToList();
        logs.ShouldContain(l =>
            l.Contains("Haftalık özet gönderim kaydı yazılamadı", StringComparison.Ordinal)
            && l.Contains("DbUpdateException", StringComparison.Ordinal)
            && (
                l.Contains(owner.UserId.ToString(), StringComparison.Ordinal)
                || l.Contains(finance.UserId.ToString(), StringComparison.Ordinal)
            )
        );
        foreach (var line in logs)
        {
            line.ShouldNotContain(WeeklySummaryHooks.SaveFailureMarker, Case.Insensitive);
            line.ShouldNotContain(owner.Email, Case.Insensitive);
            line.ShouldNotContain(finance.Email, Case.Insensitive);
        }

        (await Factory.DispatchesAsync(owner)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task WeeklySummary_DispatchRow_NoPersonalData()
    {
        using var client = Factory.CreateClient();
        var (owner, finance) = await TenantWithFinanceAsync(client, "Kayıt Sütunları");

        await Factory.RunAsync(WeeklySummaryFixture.Now);

        Factory.Mail.SingleTo(owner.Email);
        await Factory.WithTenantDbAsync(owner, async db =>
        {
            (await ColumnsAsync(db, "weekly_summary_dispatches")).ShouldBe([
                "attempts",
                "id",
                "last_attempt_at",
                "organization_id",
                "sent_at",
                "status",
                "user_id",
                "week_start",
            ]);
            (await ColumnsAsync(db, "weekly_summary_preferences")).ShouldBe([
                "enabled",
                "organization_id",
                "updated_at",
                "user_id",
            ]);
            var text = string.Join(
                '|',
                await db
                    .WeeklySummaryDispatches.AsNoTracking()
                    .Select(d => d.Id + ";" + d.UserId + ";" + d.Status + ";" + d.Attempts)
                    .ToListAsync()
            );
            text.ShouldNotContain(owner.Email, Case.Insensitive);
            text.ShouldNotContain(finance.Email, Case.Insensitive);
        });
        (await Factory.DispatchesAsync(owner))
            .Select(d => d.UserId)
            .Order()
            .ShouldBe(new[] { owner.UserId, finance.UserId }.Order());
    }

    [Fact]
    public async Task WeeklySummary_Logs_NoEmailOrAmount()
    {
        using var client = Factory.CreateClient();
        var (owner, finance) = await TenantWithFinanceAsync(
            client,
            "Log Denetimi",
            amount: "7.654,00"
        );
        Factory.Mail.FailFor(owner.Email, times: 1);
        var before = Factory.CapturedLogs.Count;

        await Factory.RunAsync(WeeklySummaryFixture.Now);

        Factory.Mail.SingleTo(finance.Email);
        var logs = Factory.CapturedLogs.Skip(before).ToList();
        logs.ShouldContain(l =>
            l.Contains("Haftalık özet gönderilemedi", StringComparison.Ordinal)
            && l.Contains(owner.UserId.ToString(), StringComparison.Ordinal)
        );
        foreach (var line in logs)
        {
            line.ShouldNotContain(owner.Email, Case.Insensitive);
            line.ShouldNotContain(finance.Email, Case.Insensitive);
            line.ShouldNotContain("@x-test.example", Case.Insensitive);
            line.ShouldNotContain(owner.UserName);
            line.ShouldNotContain(finance.UserName);
            line.ShouldNotContain("₺");
            line.ShouldNotContain("7.654");
            line.ShouldNotContain("7654");
            line.ShouldNotContain("Haftalık karne ·");
        }
    }

    private async Task<(WeeklySummaryDispatchStatus, int)> Single(TestTenant tenant)
    {
        var row = (await Factory.DispatchesAsync(tenant)).Single();
        return (row.Status, row.Attempts);
    }

    /// <summary>Sahip (varsayılan açık), isteğe bağlı özeti açmış Finans ve bir açık teklif.</summary>
    private async Task<(TestTenant Owner, TestTenant Finance)> TenantWithFinanceAsync(
        HttpClient client,
        string name,
        bool finance = true,
        string amount = "1.000,00"
    )
    {
        var (owner, token, customer) = await client.SummaryTenantAsync(Factory, name);
        _ = await client.SentAsync(
            token,
            customer,
            "Açık",
            new(2026, 12, 1),
            new(2026, 12, 1),
            amount
        );
        var user = await Factory.AddUserAsync(owner, $"Finans {name}", UserRole.Finance);
        if (finance)
        {
            _ = await client.SetPreferenceOkAsync(await client.TokenForAsync(Factory, user), true);
        }

        return (owner, user);
    }

    private static async Task<List<string>> ColumnsAsync(
        Persistence.Contexts.ScorecardDbContext db,
        string table
    )
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync();
        }

        await using DbCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT column_name FROM information_schema.columns WHERE table_schema = 'public' AND table_name = @t ORDER BY column_name";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "t";
        parameter.Value = table;
        command.Parameters.Add(parameter);
        var columns = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            columns.Add(reader.GetString(0));
        }

        return columns;
    }
}
