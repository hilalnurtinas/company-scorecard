using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using Microsoft.EntityFrameworkCore;
using static CompanyScorecard.WebAPI.IntegrationTests.Notifications.WeeklySummaryRequests;

namespace CompanyScorecard.WebAPI.IntegrationTests.Notifications;

/// <summary>
/// Spec 0038 — AC-2 (Req 1, 4): kurum saatine göre pazartesi 07:59'da hazırlanmaz, 08:00'de hazırlanır; pazar tarihli
/// tahsilat geçen haftaya, pazartesi tarihli bu haftaya girer; saat dilimi farklı iki kurum kendi 08:00'inde alır;
/// 11:30'da açılan sunucu o gün gönderir ("11:30 itibarıyla"), 12:01'de açılırsa o hafta göndermez.
/// </summary>
[Collection(WeeklySummaryCollection.Name)]
[Trait("Category", "Integration")]
public sealed class WeeklySummaryScheduleTests(WeeklySummaryFixture fixture)
{
    private ApiFactory Factory => fixture.Factory;

    [Fact]
    public async Task WeeklySummary_Before0800_NotSent()
    {
        using var client = Factory.CreateClient();
        var (owner, token, customer) = await client.SummaryTenantAsync(Factory, "Saat Sınırı");
        _ = await client.SentAsync(token, customer, "Açık", new(2026, 12, 1), new(2026, 12, 1));

        await Factory.RunAsync(LocalIstanbul(2026, 12, 14, 7, 59));
        Factory.Mail.To(owner.Email).ShouldBeEmpty();
        (await Factory.DispatchesAsync(owner)).ShouldBeEmpty();

        await Factory.RunAsync(LocalIstanbul(2026, 12, 14, 8, 0));
        var mail = Factory.Mail.SingleTo(owner.Email);
        mail.Subject.ShouldEndWith("· 14 Aralık 2026");
        mail.VisibleText().ShouldNotContain("itibarıyla");

        // Pencere içinde tekrar tetiklenmesi (dakikalık zamanlayıcı) ikinci e-posta göndermez.
        await Factory.RunAsync(LocalIstanbul(2026, 12, 14, 8, 1));
        await Factory.RunAsync(LocalIstanbul(2026, 12, 14, 11, 59));
        Factory.Mail.To(owner.Email).Count.ShouldBe(1);
    }

    [Fact]
    public async Task WeeklySummary_WeekBoundary_SundayVsMonday()
    {
        using var client = Factory.CreateClient();
        var (owner, token, customer) = await client.SummaryTenantAsync(Factory, "Hafta Sınırı");
        var (_, november) = await client.WonJobAsync(
            token,
            customer,
            "Kasım",
            new DateOnly(2026, 11, 2),
            "1.000",
            1,
            "2026-11"
        );
        var (_, december) = await client.WonJobAsync(
            token,
            customer,
            "Aralık",
            new DateOnly(2026, 11, 2),
            "2.000",
            1,
            "2026-12"
        );

        // Pazar 29 Kasım (23 – 29 Kasım haftası) ve pazartesi 30 Kasım (30 Kasım – 6 Aralık haftası).
        _ = await client.CollectOkAsync(
            token,
            november.JobLines()[0].GetProperty("id").GetGuid(),
            "1.000,00",
            new DateOnly(2026, 11, 29)
        );
        _ = await client.CollectOkAsync(
            token,
            december.JobLines()[0].GetProperty("id").GetGuid(),
            "2.000,00",
            new DateOnly(2026, 11, 30)
        );

        await Factory.RunAsync(LocalIstanbul(2026, 11, 30));
        await Factory.RunAsync(LocalIstanbul(2026, 12, 7));

        var mails = Factory.Mail.To(owner.Email);
        mails.Count.ShouldBe(2);
        foreach (var body in new[] { mails[0].VisibleText(), mails[0].PlainText() })
        {
            body.ShouldContain("Geçen hafta (23–29 Kasım) ₺1.000 tahsil edildi (1 tahsilat)");
            body.ShouldNotContain("teklif kazanıldı");
        }

        foreach (var body in new[] { mails[1].VisibleText(), mails[1].PlainText() })
        {
            body.ShouldContain(
                "Geçen hafta (30 Kasım – 6 Aralık) ₺2.000 tahsil edildi (1 tahsilat)"
            );
            body.ShouldNotContain("teklif kazanıldı");
        }
    }

    [Fact]
    public async Task WeeklySummary_TwoTimeZones()
    {
        using var client = Factory.CreateClient();
        var (istanbul, istanbulToken, istanbulCustomer) = await client.SummaryTenantAsync(
            Factory,
            "İstanbul Saati"
        );
        var (london, londonToken, londonCustomer) = await client.SummaryTenantAsync(
            Factory,
            "Londra Saati"
        );
        _ = await client.SentAsync(
            istanbulToken,
            istanbulCustomer,
            "A",
            new(2026, 12, 1),
            new(2026, 12, 1)
        );
        _ = await client.SentAsync(
            londonToken,
            londonCustomer,
            "B",
            new(2026, 12, 1),
            new(2026, 12, 1)
        );
        await Factory.WithTenantDbAsync(london, db =>
            db.Organizations.Where(o => o.Id == london.OrganizationId)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.TimeZoneId, "Europe/London"))
        );

        // 05:00 UTC: İstanbul 08:00 (gönderilir), Londra 05:00 (henüz değil).
        await Factory.RunAsync(new DateTimeOffset(2026, 12, 14, 5, 0, 0, TimeSpan.Zero));
        Factory.Mail.To(istanbul.Email).Count.ShouldBe(1);
        Factory.Mail.To(london.Email).ShouldBeEmpty();

        // 07:59 UTC: Londra 07:59 — hâlâ değil.
        await Factory.RunAsync(new DateTimeOffset(2026, 12, 14, 7, 59, 0, TimeSpan.Zero));
        Factory.Mail.To(london.Email).ShouldBeEmpty();

        // 08:00 UTC: Londra 08:00 (olağan, "itibarıyla" yok); İstanbul 11:00 — zaten gönderildi.
        await Factory.RunAsync(new DateTimeOffset(2026, 12, 14, 8, 0, 0, TimeSpan.Zero));
        var londonMail = Factory.Mail.SingleTo(london.Email);
        londonMail.Subject.ShouldEndWith("· 14 Aralık 2026");
        londonMail.VisibleText().ShouldNotContain("itibarıyla");
        Factory.Mail.To(istanbul.Email).Count.ShouldBe(1);
    }

    [Fact]
    public async Task WeeklySummary_Catchup_Until1200()
    {
        using var client = Factory.CreateClient();
        var (owner, token, customer) = await client.SummaryTenantAsync(Factory, "Telafi");
        _ = await client.SentAsync(token, customer, "Açık", new(2026, 12, 1), new(2026, 12, 1));

        // 14 Aralık: sunucu 11:30'da açılır — o gün gönderilir, hazırlama saatiyle.
        await Factory.RunAsync(LocalIstanbul(2026, 12, 14, 11, 30));
        var late = Factory.Mail.SingleTo(owner.Email);
        late.Subject.ShouldBe($"Haftalık karne · {owner.OrganizationName} · 14 Aralık 2026");
        late.VisibleText().ShouldContain("14 Aralık 2026 11:30 itibarıyla");
        late.PlainText().ShouldContain("14 Aralık 2026 11:30 itibarıyla");

        // 21 Aralık: sunucu 12:01'de açılır — o hafta gönderilmez (gün içinde de).
        await Factory.RunAsync(LocalIstanbul(2026, 12, 21, 12, 1));
        await Factory.RunAsync(LocalIstanbul(2026, 12, 21, 15, 0));
        await Factory.RunAsync(LocalIstanbul(2026, 12, 22, 8, 0));
        Factory.Mail.To(owner.Email).Count.ShouldBe(1);
        (await Factory.DispatchesAsync(owner))
            .Select(d => d.WeekStart)
            .ShouldBe([new DateOnly(2026, 12, 14)]);
    }
}
