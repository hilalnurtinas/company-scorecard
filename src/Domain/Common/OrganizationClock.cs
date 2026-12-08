namespace CompanyScorecard.Domain.Common;

/// <summary>
/// Kurumun takvimi: "bugün" ve yıl kurumun saat dilimine göredir (docs/conventions.md, Zaman). v1'de
/// kurum ayarı yok; saat dilimi sabit <c>Europe/Istanbul</c> (spec 0006, plan R2). Ayar geldiğinde
/// yalnız burası değişir. An her zaman enjekte edilen <see cref="TimeProvider"/>'dan gelir.
/// </summary>
public static class OrganizationClock
{
    public const string TimeZoneId = "Europe/Istanbul";

    private static readonly TimeZoneInfo TimeZone = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);

    /// <summary>Verilen anın kurumun saat dilimindeki yerel karşılığı.</summary>
    public static DateTimeOffset LocalTime(DateTimeOffset instant) =>
        TimeZoneInfo.ConvertTime(instant, TimeZone);

    /// <summary>Verilen anda kurumun takvimindeki gün.</summary>
    public static DateOnly Today(DateTimeOffset instant) =>
        DateOnly.FromDateTime(LocalTime(instant).DateTime);

    /// <summary>Verilen anda kurumun takvimindeki yıl.</summary>
    public static int Year(DateTimeOffset instant) => LocalTime(instant).Year;

    public static DateOnly Today(TimeProvider timeProvider) => Today(timeProvider.GetUtcNow());
}
