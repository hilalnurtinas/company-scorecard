using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Notifications;

/// <summary>
/// Haftalık özetin haftası ve gönderim penceresi (spec 0038 Req 1, 4, 8): özet kurumun saat dilimine göre pazartesi
/// 08:00'de hazırlanır; sunucu 08:00'de çalışmıyorsa aynı gün 12:00'ye kadar telafi edilir (08:00 ≤ t &lt; 12:00),
/// sonra o hafta atlanır. Hafta pazartesi tarihiyle anılır; "geçen hafta" bir önceki pazartesi – pazar (kurum
/// takvimi). Saf hesap; saat dışarıdan verilir (<see cref="TimeProvider"/>).
/// </summary>
public readonly record struct SummaryWeek
{
    /// <summary>Pencerenin başladığı saat (dahil).</summary>
    public const int WindowStartHour = 8;

    /// <summary>Pencerenin bittiği saat (hariç): 12:00'de ve sonrasında o hafta gönderilmez.</summary>
    public const int WindowEndHour = 12;

    public SummaryWeek(DateOnly monday)
    {
        if (monday.DayOfWeek != DayOfWeek.Monday)
        {
            throw new ArgumentException("Hafta pazartesi tarihiyle anılır.", nameof(monday));
        }

        Monday = monday;
    }

    /// <summary>Haftanın pazartesisi (kurum takvimi); gönderim kaydının anahtarı.</summary>
    public DateOnly Monday { get; }

    /// <summary>Geçen haftanın pazartesisi.</summary>
    public DateOnly PreviousWeekStart => Monday.AddDays(-7);

    /// <summary>Geçen haftanın pazarı (dahil).</summary>
    public DateOnly PreviousWeekEnd => Monday.AddDays(-1);

    /// <summary>Özetin "bu ay"ı: pazartesinin ayı.</summary>
    public Period ThisMonth => Period.FromDate(Monday);

    /// <summary>Pazartesi ayın 1–7. günündeyse geçen ayın kapanışı gösterilir (Req 8).</summary>
    public bool IsFirstWeekOfMonth => Monday.Day <= 7;

    /// <summary>Geçen ay (kapanış satırı için).</summary>
    public Period PreviousMonth => ThisMonth.AddMonths(-1);

    /// <summary>
    /// Verilen anın kurum saatindeki karşılığı pencerenin içindeyse (pazartesi, 08:00 ≤ saat &lt; 12:00) o hafta;
    /// değilse <c>null</c>.
    /// </summary>
    public static SummaryWeek? InWindow(DateTimeOffset organizationLocalTime)
    {
        if (
            organizationLocalTime.DayOfWeek != DayOfWeek.Monday
            || organizationLocalTime.Hour < WindowStartHour
            || organizationLocalTime.Hour >= WindowEndHour
        )
        {
            return null;
        }

        return new SummaryWeek(DateOnly.FromDateTime(organizationLocalTime.DateTime));
    }

    /// <summary>
    /// 08:00'de (08:00:00–08:00:59) hazırlanan özet olağandır; başka saatte hazırlanan (yeniden deneme, telafi) e-posta
    /// hazırlama saatini "… itibarıyla" ile yazar (Req 4).
    /// </summary>
    public static bool IsOnTime(DateTimeOffset organizationLocalTime) =>
        organizationLocalTime.Hour == WindowStartHour && organizationLocalTime.Minute == 0;

    /// <summary>Anın verilen saat dilimindeki yerel karşılığı (kurum saati).</summary>
    public static DateTimeOffset LocalTime(DateTimeOffset instant, string timeZoneId) =>
        TimeZoneInfo.ConvertTime(instant, TimeZoneInfo.FindSystemTimeZoneById(timeZoneId));

    /// <summary>Kurum takvimindeki günün başlangıç anı (yerel 00:00), verilen saat diliminde.</summary>
    public static DateTimeOffset StartOfDay(DateOnly day, string timeZoneId)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        var local = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }
}
