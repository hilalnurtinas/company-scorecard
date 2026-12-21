using System.Net;
using System.Text.RegularExpressions;
using CompanyScorecard.Application.Common.Notifications;
using CompanyScorecard.Application.Features.Notifications.Content;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Notifications;

namespace CompanyScorecard.Infrastructure.UnitTests.Notifications;

/// <summary>
/// Spec 0038 — AC-1, AC-5, AC-6, AC-8 (Req 4–9; mockup 0038 <c>#eposta-*</c>): konu, Türkçe tarih ve tutar biçimi
/// (BR-15), hedefsiz/gecikmesiz/hareketsiz metinler, "ve N satır daha", ayın ilk haftası, "itibarıyla", bağlantılar;
/// HTML ve düz metin aynı bilgileri taşır; değişken metin HTML'de kodlanır.
/// </summary>
public sealed partial class WeeklySummaryMessageTests
{
    private static readonly WeeklySummaryLinks Links = new("https://karne.example/");

    private static readonly SummaryWeek Week = new(new DateOnly(2026, 12, 21));

    private static readonly DateTimeOffset At0800 = new(
        2026,
        12,
        21,
        8,
        0,
        0,
        TimeSpan.FromHours(3)
    );

    [Fact]
    public void Render_UsualWeek_SubjectCardsMovementAndLines()
    {
        var message = WeeklySummaryMessage.Render(Usual(), Links, "TOKEN_1", "ayse@boreas.example");

        message.To.ShouldBe("ayse@boreas.example");
        message.Subject.ShouldBe("Haftalık karne · Boreas Mühendislik A.Ş. · 21 Aralık 2026");
        string[] facts =
        [
            "Haftalık karne özeti",
            "Boreas Mühendislik A.Ş. · 21 Aralık 2026 · Tüm tutarlar KDV hariç",
            "Bu ay hedef → gerçekleşme",
            "₺4.500.000 → ₺3.280.000",
            "%72 · Aralık 2026",
            "₺2.140.000",
            "9 teklif",
            "₺2.802.000",
            "gelir ₺3.280.000 · gider ₺478.000",
            "₺340.000",
            "3 satır · en eskisi 51 gün",
            "Geçen hafta (14–20 Aralık)",
            "₺612.000 tahsil edildi (4 tahsilat) · 2 teklif kazanıldı (₺870.000) · 1 teklifsiz iş açıldı",
            "En eski geciken tahsilatlar",
            "İŞ-006",
            "Şimşek Elektrik Taahhüt",
            "Ekim 2026",
            "₺105.000",
            "GECİKTİ · 51 g",
            "Karneyi aç",
            "Bu e-postayı Şirket Karnesi'nde haftalık özeti açık olduğu için aldınız.",
            "Bu özeti almak istemiyorum",
        ];
        var html = VisibleText(message.HtmlBody);
        foreach (var fact in facts)
        {
            html.ShouldContain(fact, Case.Sensitive);
            message.TextBody.ShouldContain(fact, Case.Sensitive);
        }

        message.HtmlBody.ShouldContain("role=\"presentation\"");
        message.HtmlBody.ShouldContain("href=\"https://karne.example/\"");
        message.HtmlBody.ShouldContain("href=\"https://karne.example/ozet-kapat#TOKEN_1\"");
        message.TextBody.ShouldContain("https://karne.example/ozet-kapat#TOKEN_1");
        html.ShouldNotContain("itibarıyla");
        html.ShouldNotContain("satır daha");
        html.ShouldNotContain("Geçen ayın kapanışı");
    }

    [Fact]
    public void Render_NoTargetNoOverdueNoMovement_EmptyStates()
    {
        var content = Usual() with
        {
            Target = new WeeklySummaryTarget(new Period(2026, 12), 145_000m, null, null),
            Overdue = new WeeklySummaryOverdue(0m, 0, []),
            Movement = new WeeklySummaryMovement(0m, 0, 0, 0m, 0),
            Income = 145_000m,
            Expense = 162_000m,
        };

        var message = WeeklySummaryMessage.Render(content, Links, "T", "selin@mavikule.example");

        foreach (var body in new[] { VisibleText(message.HtmlBody), message.TextBody })
        {
            body.ShouldContain("Bu ay gerçekleşme");
            body.ShouldContain("Bu ay için hedef yok");
            body.ShouldNotContain("Bu ay hedef →");
            body.ShouldContain("Geciken tahsilat yok");
            body.ShouldContain("₺0");
            body.ShouldContain("Geçen hafta tahsilat ya da yeni iş yok.");
            body.ShouldNotContain("En eski geciken tahsilatlar");
            body.ShouldContain("−₺17.000");
        }
    }

    [Fact]
    public void Render_SevenOverdueLines_FiveShownAndMore()
    {
        var lines = Enumerable
            .Range(1, 5)
            .Select(i => new WeeklySummaryOverdueLine(
                $"İŞ-00{i}",
                $"Müşteri {i}",
                new Period(2026, 10),
                1000m,
                51
            ))
            .ToList();
        var content = Usual() with { Overdue = new WeeklySummaryOverdue(7000m, 7, lines) };

        var message = WeeklySummaryMessage.Render(content, Links, "T", "a@b.example");

        VisibleText(message.HtmlBody).ShouldContain("ve 2 satır daha");
        message.TextBody.ShouldContain("ve 2 satır daha");
        CountOf(message.TextBody, "GECİKTİ · ").ShouldBe(5);
    }

    [Fact]
    public void Render_FirstWeekOfMonth_PreviousMonthClosing()
    {
        var content = Usual() with
        {
            Week = new SummaryWeek(new DateOnly(2026, 12, 7)),
            PreparedAt = new DateTimeOffset(2026, 12, 7, 8, 0, 0, TimeSpan.FromHours(3)),
            PreviousMonth = new WeeklySummaryClosing(
                new Period(2026, 11),
                3_950_000m,
                4_200_000m,
                94
            ),
        };

        var message = WeeklySummaryMessage.Render(content, Links, "T", "a@b.example");

        message.Subject.ShouldBe("Haftalık karne · Boreas Mühendislik A.Ş. · 7 Aralık 2026");
        const string closing =
            "Geçen ayın kapanışı (Kasım 2026): hedef ₺4.200.000 → gerçekleşme ₺3.950.000 · %94";
        VisibleText(message.HtmlBody).ShouldContain(closing);
        message.TextBody.ShouldContain(closing);
        message.TextBody.ShouldContain("Geçen hafta (30 Kasım – 6 Aralık)");

        var noTarget = content with
        {
            PreviousMonth = new WeeklySummaryClosing(new Period(2026, 11), 3_950_000m, null, null),
        };
        WeeklySummaryMessage
            .Render(noTarget, Links, "T", "a@b.example")
            .TextBody.ShouldContain("Geçen ayın kapanışı (Kasım 2026): gerçekleşme ₺3.950.000");
    }

    [Fact]
    public void Render_PreparedLate_ShowsAsOfTime()
    {
        var content = Usual() with
        {
            PreparedAt = new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.FromHours(3)),
        };

        var message = WeeklySummaryMessage.Render(content, Links, "T", "a@b.example");

        message.Subject.ShouldBe("Haftalık karne · Boreas Mühendislik A.Ş. · 21 Aralık 2026");
        VisibleText(message.HtmlBody).ShouldContain("21 Aralık 2026 09:00 itibarıyla");
        message.TextBody.ShouldContain("21 Aralık 2026 09:00 itibarıyla");
    }

    [Fact]
    public void Render_VariableText_HtmlEncoded()
    {
        var content = Usual() with
        {
            OrganizationName = "<script>alert(1)</script> & Ortak",
            Overdue = new WeeklySummaryOverdue(
                10m,
                1,
                [
                    new WeeklySummaryOverdueLine(
                        "İŞ-001",
                        "\"Tırnak\" <b>Kalın</b>",
                        new Period(2026, 11),
                        10m,
                        3
                    ),
                ]
            ),
        };

        var message = WeeklySummaryMessage.Render(content, Links, "T", "a@b.example");

        message.HtmlBody.ShouldNotContain("<script>");
        message.HtmlBody.ShouldNotContain("<b>Kalın</b>");
        message.HtmlBody.ShouldContain("&lt;script&gt;");
        VisibleText(message.HtmlBody).ShouldContain("<script>alert(1)</script> & Ortak");
        VisibleText(message.HtmlBody).ShouldContain("\"Tırnak\" <b>Kalın</b>");
    }

    [Theory]
    [InlineData("0", "₺0")]
    [InlineData("1234567.49", "₺1.234.567")]
    [InlineData("1234567.50", "₺1.234.568")]
    [InlineData("-62000", "−₺62.000")]
    [InlineData("-0.4", "₺0")]
    public void Money_TurkishWholeAmounts(string value, string expected) =>
        WeeklySummaryMessage
            .Money(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture))
            .ShouldBe(expected);

    [Fact]
    public void Render_NoPersonNameInBody()
    {
        var message = WeeklySummaryMessage.Render(Usual(), Links, "T", "ayse@boreas.example");

        message.HtmlBody.ShouldNotContain("ayse@boreas.example");
        message.TextBody.ShouldNotContain("ayse@boreas.example");
        message.ToString().ShouldNotContain("ayse");
    }

    private static WeeklySummaryContent Usual() =>
        new(
            "Boreas Mühendislik A.Ş.",
            Week,
            At0800,
            new WeeklySummaryTarget(new Period(2026, 12), 3_280_000m, 4_500_000m, 72),
            2_140_000m,
            9,
            3_280_000m,
            478_000m,
            new WeeklySummaryOverdue(
                340_000m,
                3,
                [
                    new WeeklySummaryOverdueLine(
                        "İŞ-006",
                        "Şimşek Elektrik Taahhüt",
                        new Period(2026, 10),
                        105_000m,
                        51
                    ),
                    new WeeklySummaryOverdueLine(
                        "İŞ-003",
                        "Lale Tekstil A.Ş.",
                        new Period(2026, 11),
                        186_666.67m,
                        21
                    ),
                    new WeeklySummaryOverdueLine(
                        "İŞ-011",
                        "Deniz Lojistik A.Ş.",
                        new Period(2026, 11),
                        48_333.33m,
                        21
                    ),
                ]
            ),
            new WeeklySummaryMovement(612_000m, 4, 2, 870_000m, 1),
            null
        );

    /// <summary>HTML'nin görünen metni: etiketler atılır, varlıklar çözülür, boşluk tekleşir.</summary>
    private static string VisibleText(string html) =>
        Spaces().Replace(WebUtility.HtmlDecode(Tags().Replace(html, " ")), " ");

    private static int CountOf(string text, string value) =>
        (text.Length - text.Replace(value, string.Empty, StringComparison.Ordinal).Length)
        / value.Length;

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
