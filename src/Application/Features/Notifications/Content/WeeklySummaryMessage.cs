using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using CompanyScorecard.Application.Common.Notifications;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Scorecard;

namespace CompanyScorecard.Application.Features.Notifications.Content;

/// <summary>
/// Özetin iletisi (spec 0038 Req 4–9; mockup 0038 <c>#eposta-*</c>): konu, tablo düzenli HTML (düzen tabloları
/// <c>role="presentation"</c>) ve aynı bilgileri taşıyan düz metin. Tutarlar kuruşsuz, bin ayraçlı, <c>₺</c> önde;
/// negatif net <c>−₺62.000</c> (BR-15). Kurum adı, müşteri unvanı ve iş numarası gibi değişken metinler HTML'de
/// kodlanır. Gövdede hiçbir kullanıcının adı ya da adresi yoktur; alıcı yalnız <see cref="EmailMessage.To"/>'dadır.
/// </summary>
public static class WeeklySummaryMessage
{
    private const string Font = "font-family:Inter,'Segoe UI',Arial,sans-serif;";
    private const string Eyebrow =
        "font-size:14px;line-height:20px;font-weight:600;letter-spacing:.06em;text-transform:uppercase;";

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    // Türkçe harfler, ₺, → ve − kaçışsız kalır; <, >, &, " ve ' kodlanır.
    private static readonly HtmlEncoder Html = HtmlEncoder.Create(UnicodeRanges.All);

    public static EmailMessage Render(
        WeeklySummaryContent content,
        WeeklySummaryLinks links,
        string unsubscribeToken,
        string recipient
    )
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(links);
        var unsubscribe = links.Unsubscribe(unsubscribeToken);
        return new EmailMessage(
            recipient,
            Subject(content),
            RenderHtml(content, links.Scorecard, unsubscribe),
            RenderText(content, links.Scorecard, unsubscribe)
        );
    }

    /// <summary>Konu: "Haftalık karne · &lt;kurum adı&gt; · 21 Aralık 2026".</summary>
    public static string Subject(WeeklySummaryContent content) =>
        $"Haftalık karne · {content.OrganizationName} · {Day(content.Week.Monday)}";

    /// <summary>Tutar: <c>₺4.500.000</c>, negatifse <c>−₺62.000</c> (U+2212); kuruşsuz, <c>AwayFromZero</c>.</summary>
    public static string Money(decimal value)
    {
        var whole = ScorecardMath.Whole(value);
        var text = "₺" + Math.Abs(whole).ToString("N0", Turkish);
        return whole < 0 ? "−" + text : text;
    }

    /// <summary>Gün: <c>21 Aralık 2026</c>.</summary>
    public static string Day(DateOnly day) => day.ToString("d MMMM yyyy", Turkish);

    /// <summary>Ay: <c>Aralık 2026</c>.</summary>
    public static string Month(Period period) => period.FirstDay.ToString("MMMM yyyy", Turkish);

    /// <summary>Geçen hafta: aynı ayda <c>14–20 Aralık</c>, ay değişiyorsa <c>30 Kasım – 6 Aralık</c>.</summary>
    public static string WeekRange(DateOnly start, DateOnly end) =>
        start.Month == end.Month
            ? $"{start.Day}–{end.ToString("d MMMM", Turkish)}"
            : $"{start.ToString("d MMMM", Turkish)} – {end.ToString("d MMMM", Turkish)}";

    /// <summary>Başlıktaki tarih: 08:00'de gün; başka saatte <c>21 Aralık 2026 09:00 itibarıyla</c>.</summary>
    public static string Stamp(WeeklySummaryContent content) =>
        content.OnTime
            ? Day(content.Week.Monday)
            : $"{Day(content.Week.Monday)} {content.PreparedAt.ToString("HH:mm", Turkish)} itibarıyla";

    private static string TargetEyebrow(WeeklySummaryTarget target) =>
        target.Target is null ? "Bu ay gerçekleşme" : "Bu ay hedef → gerçekleşme";

    private static string TargetValue(WeeklySummaryTarget target) =>
        target.Target is { } goal
            ? $"{Money(goal)} → {Money(target.Actual)}"
            : Money(target.Actual);

    private static string TargetMeta(WeeklySummaryTarget target) =>
        target.Target is null
            ? "Bu ay için hedef yok"
            : $"%{target.Percent} · {Month(target.Month)}";

    private static string OverdueMeta(WeeklySummaryOverdue overdue) =>
        overdue.Count == 0
            ? "Geciken tahsilat yok"
            : $"{overdue.Count} satır · en eskisi {overdue.OldestDays} gün";

    private static string? ClosingText(WeeklySummaryClosing? closing, out string label)
    {
        label = string.Empty;
        if (closing is null)
        {
            return null;
        }

        label = $"Geçen ayın kapanışı ({Month(closing.Month)}):";
        return closing.Target is { } goal
            ? $"hedef {Money(goal)} → gerçekleşme {Money(closing.Actual)} · %{closing.Percent}"
            : $"gerçekleşme {Money(closing.Actual)}";
    }

    /// <summary>Geçen haftanın parçaları (yalnız olanlar); hiçbiri yoksa boş.</summary>
    private static List<(string Strong, string Tail)> MovementParts(WeeklySummaryMovement m)
    {
        var parts = new List<(string, string)>();
        if (m.CollectedCount > 0)
        {
            parts.Add((Money(m.CollectedTotal), $" tahsil edildi ({m.CollectedCount} tahsilat)"));
        }

        if (m.WonCount > 0)
        {
            parts.Add((m.WonCount.ToString(Turkish), $" teklif kazanıldı ({Money(m.WonTotal)})"));
        }

        if (m.DirectJobCount > 0)
        {
            parts.Add((m.DirectJobCount.ToString(Turkish), " teklifsiz iş açıldı"));
        }

        return parts;
    }

    private const string NoMovement = "Geçen hafta tahsilat ya da yeni iş yok.";
    private const string Reason =
        "Bu e-postayı Şirket Karnesi'nde haftalık özeti açık olduğu için aldınız.";
    private const string UnsubscribeLabel = "Bu özeti almak istemiyorum";
    private const string OpenLabel = "Karneyi aç";
    private const string OldestTitle = "En eski geciken tahsilatlar";

    private static string RenderText(
        WeeklySummaryContent c,
        string scorecardUrl,
        string unsubscribeUrl
    )
    {
        var text = new StringBuilder();
        text.AppendLine("ŞİRKET KARNESİ");
        text.AppendLine("Haftalık karne özeti");
        text.AppendLine($"{c.OrganizationName} · {Stamp(c)} · Tüm tutarlar KDV hariç");
        text.AppendLine();
        if (ClosingText(c.PreviousMonth, out var closingLabel) is { } closing)
        {
            text.AppendLine($"{closingLabel} {closing}");
            text.AppendLine();
        }

        text.AppendLine(
            $"{TargetEyebrow(c.Target)}: {TargetValue(c.Target)} · {TargetMeta(c.Target)}"
        );
        text.AppendLine($"Açık teklif hattı: {Money(c.PipelineTotal)} · {c.PipelineCount} teklif");
        text.AppendLine(
            $"Bu ay gelir − gider: {Money(c.Net)} · gelir {Money(c.Income)} · gider {Money(c.Expense)}"
        );
        text.AppendLine($"Geciken tahsilat: {Money(c.Overdue.Total)} · {OverdueMeta(c.Overdue)}");
        text.AppendLine();
        text.AppendLine(
            $"Geçen hafta ({WeekRange(c.Week.PreviousWeekStart, c.Week.PreviousWeekEnd)})"
        );
        var parts = MovementParts(c.Movement);
        text.AppendLine(
            parts.Count == 0 ? NoMovement : string.Join(" · ", parts.Select(p => p.Strong + p.Tail))
        );
        if (c.Overdue.Oldest.Count > 0)
        {
            text.AppendLine();
            text.AppendLine(OldestTitle);
            foreach (var line in c.Overdue.Oldest)
            {
                text.AppendLine(
                    $"{line.JobNumber} · {line.CustomerTitle} · {Month(line.Period)} · {Money(line.Amount)} · GECİKTİ · {line.Days} g"
                );
            }

            if (c.Overdue.More > 0)
            {
                text.AppendLine($"ve {c.Overdue.More} satır daha");
            }
        }

        text.AppendLine();
        text.AppendLine($"{OpenLabel}: {scorecardUrl}");
        text.AppendLine();
        text.AppendLine(Reason);
        text.AppendLine($"{UnsubscribeLabel}: {unsubscribeUrl}");
        return text.ToString();
    }

    private static string E(string value) => Html.Encode(value);

    private static string Card(
        string eyebrow,
        string value,
        string meta,
        bool hero = false,
        bool danger = false
    )
    {
        var background = hero ? "#121a2b" : "#ffffff";
        var eyebrowColor = hero ? "#9aa6b8" : "#5b6576";
        var valueColor =
            hero ? "#e6ebf3"
            : danger ? "#b42318"
            : "#111827";
        var metaColor =
            hero ? "#e6ebf3"
            : danger ? "#b42318"
            : "#2f5bea";
        return $"""<td width="50%" valign="top" style="padding:6px;"><table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background:{background};border:1px solid #e3e8f0;border-radius:8px;"><tr><td style="padding:14px;{Font}"><div style="{Eyebrow}color:{eyebrowColor};">{E(eyebrow)}</div><div style="font-size:22px;line-height:30px;font-weight:700;color:{valueColor};margin-top:4px;">{E(value)}</div><div style="font-size:14px;line-height:20px;font-weight:600;color:{metaColor};margin-top:2px;">{E(meta)}</div></td></tr></table></td>""";
    }

    private static string RenderHtml(
        WeeklySummaryContent c,
        string scorecardUrl,
        string unsubscribeUrl
    )
    {
        var html = new StringBuilder();
        html.Append(
            """<!doctype html><html lang="tr"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>Haftalık karne özeti</title></head><body style="margin:0;padding:16px;background:#f1f4f9;color:#111827;">"""
        );
        html.Append(
            """<table role="presentation" width="600" cellpadding="0" cellspacing="0" align="center" style="max-width:600px;width:100%;">"""
        );
        html.Append(
            $"""<tr><td style="padding:6px 6px 14px;{Font}"><div style="font-size:14px;font-weight:800;letter-spacing:.04em;color:#111827;">ŞİRKET <span style="color:#2f5bea;">KARNESİ</span></div><div style="font-size:20px;line-height:28px;font-weight:700;color:#111827;margin-top:10px;">Haftalık karne özeti</div><div style="font-size:14px;color:#5b6576;">{E(c.OrganizationName)} · {E(Stamp(c))} · Tüm tutarlar KDV hariç</div></td></tr>"""
        );

        if (ClosingText(c.PreviousMonth, out var closingLabel) is { } closing)
        {
            html.Append(
                $"""<tr><td style="padding:0 6px 6px;"><table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background:#e3eafd;border-radius:8px;"><tr><td style="padding:10px 14px;{Font}font-size:14px;line-height:20px;color:#111827;"><b>{E(closingLabel)}</b> {E(closing)}</td></tr></table></td></tr>"""
            );
        }

        html.Append(
            """<tr><td><table role="presentation" width="100%" cellpadding="0" cellspacing="0"><tr>"""
        );
        html.Append(
            Card(TargetEyebrow(c.Target), TargetValue(c.Target), TargetMeta(c.Target), hero: true)
        );
        html.Append(Card("Açık teklif hattı", Money(c.PipelineTotal), $"{c.PipelineCount} teklif"));
        html.Append("</tr><tr>");
        html.Append(
            Card(
                "Bu ay gelir − gider",
                Money(c.Net),
                $"gelir {Money(c.Income)} · gider {Money(c.Expense)}"
            )
        );
        html.Append(
            Card(
                "Geciken tahsilat",
                Money(c.Overdue.Total),
                OverdueMeta(c.Overdue),
                danger: c.Overdue.Count > 0
            )
        );
        html.Append("</tr></table></td></tr>");

        var parts = MovementParts(c.Movement);
        var movement =
            parts.Count == 0
                ? NoMovement
                : string.Join(" · ", parts.Select(p => $"<b>{E(p.Strong)}</b>{E(p.Tail)}"));
        html.Append(
            $"""<tr><td style="padding:14px 6px 0;{Font}"><div style="{Eyebrow}color:#5b6576;">Geçen hafta ({E(WeekRange(c.Week.PreviousWeekStart, c.Week.PreviousWeekEnd))})</div><div style="font-size:14px;line-height:22px;color:#111827;margin-top:4px;">{movement}</div></td></tr>"""
        );

        if (c.Overdue.Oldest.Count > 0)
        {
            html.Append(
                $"""<tr><td style="padding:14px 6px 0;"><table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background:#ffffff;border:1px solid #e3e8f0;border-radius:8px;"><tr><td style="padding:12px 14px;"><div style="{Font}{Eyebrow}color:#5b6576;">{OldestTitle}</div><table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="margin-top:6px;">"""
            );
            foreach (var line in c.Overdue.Oldest)
            {
                html.Append(
                    $"""<tr><td style="padding:8px 0;border-top:1px solid #e3e8f0;{Font}font-size:14px;line-height:20px;color:#111827;"><b>{E(line.JobNumber)}</b> · {E(line.CustomerTitle)}<br><span style="color:#5b6576;font-size:14px;">{E(Month(line.Period))}</span></td><td align="right" style="padding:8px 0;border-top:1px solid #e3e8f0;{Font}font-size:14px;color:#111827;white-space:nowrap;"><b>{E(Money(line.Amount))}</b><br><span style="display:inline-block;margin-top:2px;padding:1px 6px;border-radius:6px;background:#fde4e1;color:#b42318;font-size:14px;font-weight:600;letter-spacing:.04em;">GECİKTİ · {line.Days} g</span></td></tr>"""
                );
            }

            if (c.Overdue.More > 0)
            {
                html.Append(
                    $"""<tr><td colspan="2" style="padding:8px 0;border-top:1px solid #e3e8f0;{Font}font-size:14px;color:#5b6576;">ve {c.Overdue.More} satır daha</td></tr>"""
                );
            }

            html.Append("</table></td></tr></table></td></tr>");
        }

        html.Append(
            $"""<tr><td align="center" style="padding:20px 6px 8px;"><a href="{E(scorecardUrl)}" style="display:inline-block;background:#2f5bea;color:#ffffff;text-decoration:none;{Font}font-weight:600;font-size:14px;padding:10px 20px;border-radius:8px;">{OpenLabel}</a></td></tr>"""
        );
        html.Append(
            $"""<tr><td style="padding:12px 6px 0;{Font}font-size:14px;line-height:20px;color:#5b6576;text-align:center;">{E(Reason)}<br><a href="{E(unsubscribeUrl)}" style="color:#5b6576;">{UnsubscribeLabel}</a></td></tr>"""
        );
        html.Append("</table></body></html>");
        return html.ToString();
    }
}
