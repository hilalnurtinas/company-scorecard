using CompanyScorecard.Application.Features.Notifications.RunWeeklySummaries;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Expenses;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Jobs;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using CompanyScorecard.WebAPI.IntegrationTests.Scorecard;
using CompanyScorecard.WebAPI.IntegrationTests.Targets;
using Microsoft.Extensions.DependencyInjection;
using NArchitecture.Core.Mediator;
using static CompanyScorecard.WebAPI.IntegrationTests.Notifications.WeeklySummaryRequests;

namespace CompanyScorecard.WebAPI.IntegrationTests.Notifications;

/// <summary>
/// Spec 0038 — AC-1, AC-4, AC-5, AC-6 (Req 3–9): pazartesi 08:00'de Sahip tek e-posta alır; dört sayı aynı anda okunan
/// karneyle birebir; geçen hafta; HTML ve düz metin aynı bilgiler; boş kurum almaz; en eski 5 geciken (iptal edilmiş iş
/// hariç), "ve N satır daha"; hedefsiz/gecikmesiz metinler; ayın ilk haftasında geçen ayın kapanışı.
/// </summary>
[Collection(WeeklySummaryCollection.Name)]
[Trait("Category", "Integration")]
public sealed class WeeklySummarySendTests(WeeklySummaryFixture fixture)
{
    private const string OpenEnded = "recurring_open_ended";

    private ApiFactory Factory => fixture.Factory;

    [Fact]
    public async Task WeeklySummary_Owner_GetsOneMail_MatchesScorecard()
    {
        using var client = Factory.CreateClient();
        var (owner, token, customer) = await ChainAsync(client, "Karne Eşi");

        var sent = await Factory.RunAsync(WeeklySummaryFixture.Now);
        var scorecard = await client.ScorecardOkAsync(token);

        sent.ShouldBeGreaterThanOrEqualTo(1);
        var mail = Factory.Mail.SingleTo(owner.Email);
        mail.Subject.ShouldBe($"Haftalık karne · {owner.OrganizationName} · 21 Aralık 2026");
        var target = scorecard.TargetCard();
        var pipeline = scorecard.PipelineCard();
        var income = scorecard.IncomeCard();
        var overdue = scorecard.OverdueCard();
        string[] heroes =
        [
            $"{Money(target.Text("targetWhole"))} → {Money(target.Text("actualWhole"))}",
            $"%{target.GetProperty("percent").GetInt32()} · Aralık 2026",
            $"Açık teklif hattı {Money(pipeline.Text("openTotalWhole"))} {pipeline.GetProperty("openCount").GetInt32()} teklif",
            $"Bu ay gelir − gider {Money(income.Text("netWhole"))} gelir {Money(income.Text("incomeWhole"))} · gider {Money(income.Text("expenseWhole"))}",
            $"Geciken tahsilat {Money(overdue.Text("overdueWhole"))} {overdue.GetProperty("overdueCount").GetInt32()} satır · en eskisi 51 gün",
        ];
        var html = mail.VisibleText();
        foreach (var hero in heroes)
        {
            html.ShouldContain(hero, Case.Sensitive);
        }

        // Bilinen veri: hedef 10.000, gerçekleşme 1.000 (%10), açık hat 4.000 (1), gider 300, geciken 1.000 (1 satır).
        html.ShouldContain("₺10.000 → ₺1.000");
        html.ShouldContain("Açık teklif hattı ₺4.000 1 teklif");
        html.ShouldContain("Bu ay gelir − gider ₺700 gelir ₺1.000 · gider ₺300");
        html.ShouldContain(
            "Geçen hafta (14–20 Aralık) ₺1.000 tahsil edildi (1 tahsilat) · 1 teklif kazanıldı (₺2.500)"
        );
        html.ShouldContain($"İŞ-001 · Müşteri");
        html.ShouldContain("Ekim 2026 ₺1.000 GECİKTİ · 51 g");
        html.ShouldContain(owner.OrganizationName + " · 21 Aralık 2026 · Tüm tutarlar KDV hariç");
        html.ShouldNotContain("itibarıyla");
        html.ShouldNotContain("Geçen ayın kapanışı");
        _ = customer;
    }

    /// <summary>
    /// VERIFY 0038 F-1 (AC-1, plan R4): süresiz işin plan ufku geçmişken özet, kurum için önce Jobs'un süresiz plan
    /// uzatmasını gönderir; dört sayı aynı anda okunan karneyle (karne okuması da uzatır) birebir aynıdır. Saat paylaşılan
    /// saati ilerletmeden, aynı veritabanında kendi saatiyle çalışan uygulamayla ilerletilir.
    /// </summary>
    [Fact]
    public async Task WeeklySummary_OpenEndedPlanLapsed_ExtendedFirst_MatchesScorecard()
    {
        using var client = Factory.CreateClient();
        var (owner, token, customer) = await client.SummaryTenantAsync(Factory, "Süresiz Ufuk");
        var won = new DateOnly(2026, 12, 1);
        var sent = await client.SentAsync(token, customer, "Süresiz bakım", won, won, "1.000,00");
        _ = await client.WinOkAsync(token, sent, won, OpenEnded, null, "2026-12");
        var jobId = (await client.JobOkAsync(token, sent.GetProperty("id").GetGuid())).JobId();
        // İlk plan: Aralık 2026 – Kasım 2027.
        (await Factory.LinesOfJobAsync(owner, jobId)).Count.ShouldBe(12);

        // Pazartesi 06.03.2028 08:00: ufuk Şubat 2029; Aralık 2027 – Şubat 2028 eksik ve geçmiş (GECİKTİ).
        var lapsed = LocalIstanbul(2028, 3, 6);
        await using var later = Factory.AtInstant(lapsed);
        await using (var scope = later.Services.CreateAsyncScope())
        {
            _ = await scope
                .ServiceProvider.GetRequiredService<ISender>()
                .Send(new RunWeeklySummariesCommand(lapsed));
        }

        // Özet komutu planı karne okunmadan önce kendisi uzattı: Aralık 2026 – Şubat 2029.
        var lines = await Factory.LinesOfJobAsync(owner, jobId);
        lines.Count.ShouldBe(27);
        lines[^1].Period.ToString().ShouldBe("2029-02");

        using var laterClient = later.CreateClient();
        var scorecard = await laterClient.ScorecardOkAsync(
            await laterClient.TokenForAsync(Factory, owner)
        );
        var mail = Factory.Mail.SingleTo(owner.Email);
        mail.Subject.ShouldBe($"Haftalık karne · {owner.OrganizationName} · 6 Mart 2028");
        var target = scorecard.TargetCard();
        var pipeline = scorecard.PipelineCard();
        var income = scorecard.IncomeCard();
        var overdue = scorecard.OverdueCard();
        string[] heroes =
        [
            $"Bu ay gerçekleşme {Money(target.Text("actualWhole"))} Bu ay için hedef yok",
            $"Açık teklif hattı {Money(pipeline.Text("openTotalWhole"))} {pipeline.GetProperty("openCount").GetInt32()} teklif",
            $"Bu ay gelir − gider {Money(income.Text("netWhole"))} gelir {Money(income.Text("incomeWhole"))} · gider {Money(income.Text("expenseWhole"))}",
            $"Geciken tahsilat {Money(overdue.Text("overdueWhole"))} {overdue.GetProperty("overdueCount").GetInt32()} satır · en eskisi 431 gün",
        ];
        var html = mail.VisibleText();
        foreach (var hero in heroes)
        {
            html.ShouldContain(hero, Case.Sensitive);
        }

        // Bilinen veri: Aralık 2026 – Şubat 2028 arası 15 × ₺1.000 GECİKTİ (uzatılan üç ay dahil).
        overdue.GetProperty("overdueCount").GetInt32().ShouldBe(15);
        html.ShouldContain("Geciken tahsilat ₺15.000 15 satır · en eskisi 431 gün");
        mail.PlainText().ShouldContain("Geciken tahsilat: ₺15.000 · 15 satır · en eskisi 431 gün");
    }

    [Fact]
    public async Task WeeklySummary_HtmlAndText_SameFacts()
    {
        using var client = Factory.CreateClient();
        var (owner, _, _) = await ChainAsync(client, "İki Biçim");

        await Factory.RunAsync(WeeklySummaryFixture.Now);

        var mail = Factory.Mail.SingleTo(owner.Email);
        string[] facts =
        [
            "Haftalık karne özeti",
            $"{owner.OrganizationName} · 21 Aralık 2026 · Tüm tutarlar KDV hariç",
            "Bu ay hedef → gerçekleşme",
            "₺10.000 → ₺1.000",
            "%10 · Aralık 2026",
            "₺4.000",
            "1 teklif",
            "₺700",
            "gelir ₺1.000 · gider ₺300",
            "1 satır · en eskisi 51 gün",
            "Geçen hafta (14–20 Aralık)",
            "₺1.000 tahsil edildi (1 tahsilat) · 1 teklif kazanıldı (₺2.500)",
            "En eski geciken tahsilatlar",
            "İŞ-001",
            "Ekim 2026",
            "GECİKTİ · 51 g",
            "Karneyi aç",
            "Bu e-postayı Şirket Karnesi'nde haftalık özeti açık olduğu için aldınız.",
            "Bu özeti almak istemiyorum",
        ];
        var html = mail.VisibleText();
        var text = mail.PlainText();
        foreach (var fact in facts)
        {
            html.ShouldContain(fact, Case.Sensitive);
            text.ShouldContain(fact, Case.Sensitive);
        }

        mail.HtmlBody.ShouldContain($"href=\"{ApiFactory.AppBaseUrl}/\"");
        mail.TextBody.ShouldContain($"Karneyi aç: {ApiFactory.AppBaseUrl}/");
        var unsubscribe = mail.UnsubscribeToken();
        mail.TextBody.ShouldContain($"{ApiFactory.AppBaseUrl}/ozet-kapat#{unsubscribe}");
    }

    [Fact]
    public async Task WeeklySummary_EmptyOrganization_Skipped()
    {
        using var client = Factory.CreateClient();
        var (empty, _) = await client.ExpenseTenantAsync(Factory, "Boş Özet");
        var (withExpense, token) = await client.ExpenseTenantAsync(Factory, "Tek Giderli Özet");
        var categories = await client.CategoryIdsAsync(token);
        _ = await client.CreateOkAsync(token, "2026-12-02", categories["Pazarlama"], "250,00");

        await Factory.RunAsync(WeeklySummaryFixture.Now);

        Factory.Mail.To(empty.Email).ShouldBeEmpty();
        (await Factory.DispatchesAsync(empty)).ShouldBeEmpty();
        var mail = Factory.Mail.SingleTo(withExpense.Email);
        mail.VisibleText().ShouldContain("gelir ₺0 · gider ₺250");
    }

    [Fact]
    public async Task WeeklySummary_OverdueTop5_AndMore_NoCancelled()
    {
        using var client = Factory.CreateClient();
        var (owner, token, customer) = await client.SummaryTenantAsync(Factory, "Geciken Beş");

        // İŞ-001: Mayıs–Kasım, 7 × ₺1.000 — hepsi GECİKTİ. İŞ-002: Nisan, ₺900 — iptal edilir (en eski olmasına rağmen
        // girmez).
        _ = await client.WonJobAsync(
            token,
            customer,
            "Yedi taksit",
            new DateOnly(2026, 5, 4),
            "7.000",
            7,
            "2026-05"
        );
        var (cancelQuote, _) = await client.WonJobAsync(
            token,
            customer,
            "İptal",
            new DateOnly(2026, 4, 6),
            "900",
            1,
            "2026-04"
        );
        _ = await client.CancelJobOkAsync(
            token,
            await client.JobOkAsync(token, cancelQuote.GetProperty("id").GetGuid()),
            "Fesih"
        );

        await Factory.RunAsync(WeeklySummaryFixture.Now);

        var mail = Factory.Mail.SingleTo(owner.Email);
        foreach (var body in new[] { mail.VisibleText(), mail.PlainText() })
        {
            body.ShouldContain("₺7.000");
            body.ShouldContain("7 satır · en eskisi 204 gün");
            body.ShouldContain("ve 2 satır daha");
            body.ShouldNotContain("İŞ-002");
            body.ShouldNotContain("Nisan 2026");
            body.ShouldNotContain("₺900");
            body.ShouldNotContain("Ekim 2026");
            body.ShouldNotContain("Kasım 2026");
        }

        var text = mail.PlainText();
        string[] order =
        [
            "Mayıs 2026 · ₺1.000 · GECİKTİ · 204 g",
            "Haziran 2026 · ₺1.000 · GECİKTİ · 174 g",
            "Temmuz 2026 · ₺1.000 · GECİKTİ · 143 g",
            "Ağustos 2026 · ₺1.000 · GECİKTİ · 112 g",
            "Eylül 2026 · ₺1.000 · GECİKTİ · 82 g",
        ];
        var positions = order.Select(o => text.IndexOf(o, StringComparison.Ordinal)).ToList();
        positions.ShouldAllBe(p => p >= 0);
        positions.ShouldBeInOrder();
    }

    [Fact]
    public async Task WeeklySummary_NoTarget_NoOverdue()
    {
        using var client = Factory.CreateClient();
        var (owner, token, customer) = await client.SummaryTenantAsync(Factory, "Hedefsiz");
        _ = await client.SentAsync(
            token,
            customer,
            "Açık teklif",
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 1),
            "3.200,00"
        );

        await Factory.RunAsync(WeeklySummaryFixture.Now);

        var mail = Factory.Mail.SingleTo(owner.Email);
        foreach (var body in new[] { mail.VisibleText(), mail.PlainText() })
        {
            body.ShouldContain("Bu ay gerçekleşme");
            body.ShouldContain("Bu ay için hedef yok");
            body.ShouldNotContain("Bu ay hedef →");
            body.ShouldContain("Geciken tahsilat yok");
            body.ShouldNotContain("En eski geciken tahsilatlar");
            body.ShouldContain("Geçen hafta tahsilat ya da yeni iş yok.");
            body.ShouldContain("₺3.200");
        }
    }

    [Fact]
    public async Task WeeklySummary_FirstWeek_PreviousMonthClosing()
    {
        using var client = Factory.CreateClient();
        var (owner, token, customer) = await client.SummaryTenantAsync(Factory, "Ay Başı");
        _ = await client.SetTargetOkAsync(token, 2026, TargetScope.Month, 11, "5.000");

        // Ekim–Aralık 3 × ₺1.000: Ekim satırı Kasım'da (Kasım gerçekleşmesi), Kasım satırı Aralık'ta tahsil edilir.
        var (_, job) = await client.WonJobAsync(
            token,
            customer,
            "Üç taksit",
            new DateOnly(2026, 10, 5),
            "3.000",
            3,
            "2026-10"
        );
        _ = await client.CollectOkAsync(
            token,
            job.JobLines()[0].GetProperty("id").GetGuid(),
            "1.000,00",
            new DateOnly(2026, 11, 10)
        );
        _ = await client.CollectOkAsync(
            token,
            job.JobLines()[1].GetProperty("id").GetGuid(),
            "1.000,00",
            new DateOnly(2026, 12, 3)
        );

        await Factory.RunAsync(LocalIstanbul(2026, 12, 7));
        await Factory.RunAsync(LocalIstanbul(2026, 12, 14));
        await Factory.RunAsync(LocalIstanbul(2027, 1, 4));

        var mails = Factory.Mail.To(owner.Email);
        mails.Count.ShouldBe(3);
        mails[0].Subject.ShouldEndWith("· 7 Aralık 2026");
        mails[0]
            .VisibleText()
            .ShouldContain(
                "Geçen ayın kapanışı (Kasım 2026): hedef ₺5.000 → gerçekleşme ₺1.000 · %20"
            );
        mails[0]
            .PlainText()
            .ShouldContain(
                "Geçen ayın kapanışı (Kasım 2026): hedef ₺5.000 → gerçekleşme ₺1.000 · %20"
            );
        mails[1].Subject.ShouldEndWith("· 14 Aralık 2026");
        mails[1].VisibleText().ShouldNotContain("Geçen ayın kapanışı");
        mails[1].PlainText().ShouldNotContain("Geçen ayın kapanışı");
        mails[2].Subject.ShouldEndWith("· 4 Ocak 2027");
        mails[2]
            .VisibleText()
            .ShouldContain("Geçen ayın kapanışı (Aralık 2026): gerçekleşme ₺1.000");
        mails[2].VisibleText().ShouldNotContain("Geçen ayın kapanışı (Aralık 2026): hedef");
    }

    /// <summary>
    /// AC-1 verisi (bugün pazartesi 21.12.2026): Aralık hedefi ₺10.000; Ekim–Mart 6 × ₺1.000 iş (Ekim GECİKTİ, 51 gün;
    /// Kasım satırı 15 Aralık'ta tahsil — geçen hafta ve bu ayın gerçekleşmesi); 16 Aralık'ta kazanılan ₺2.500 tek
    /// seferlik iş (geçen hafta); ₺4.000 açık teklif; 2 Aralık'ta ₺300 gider.
    /// </summary>
    private async Task<(TestTenant Owner, string Token, Guid Customer)> ChainAsync(
        HttpClient client,
        string name
    )
    {
        var (owner, token, customer) = await client.SummaryTenantAsync(Factory, name);
        _ = await client.SetTargetOkAsync(token, 2026, TargetScope.Month, 12, "10.000");
        var (_, job) = await client.WonJobAsync(
            token,
            customer,
            "Altı taksit",
            new DateOnly(2026, 10, 5),
            "6.000",
            6,
            "2026-10"
        );
        _ = await client.CollectOkAsync(
            token,
            job.JobLines()[1].GetProperty("id").GetGuid(),
            "1.000,00",
            new DateOnly(2026, 12, 15)
        );
        _ = await client.WonJobAsync(
            token,
            customer,
            "Kazanılan",
            new DateOnly(2026, 12, 16),
            "2.500",
            1,
            "2026-12"
        );
        _ = await client.SentAsync(
            token,
            customer,
            "Açık",
            new DateOnly(2026, 12, 10),
            new DateOnly(2026, 12, 10),
            "4.000,00"
        );
        var categories = await client.CategoryIdsAsync(token);
        _ = await client.CreateOkAsync(token, "2026-12-02", categories["Pazarlama"], "300,00");
        return (owner, token, customer);
    }
}
