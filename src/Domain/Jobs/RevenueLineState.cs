using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Jobs;

/// <summary>
/// Satırın görünen durumu (BR-7): BEKLİYOR · GECİKTİ · TAHSİL EDİLDİ; spec 0031: iptal edilmiş işin tahsil edilmemiş
/// satırı İPTAL (saklanmaz).
/// </summary>
public enum RevenueLineDisplayStatus
{
    Pending = 1,
    Overdue = 2,
    Collected = 3,
    Cancelled = 4,
}

/// <summary>
/// Satırın görünen durumu ve gecikme günü (BR-7; spec 0012 Req 2, plan R3) — saf, tek kaynak. GECİKTİ
/// saklanmaz: BEKLİYOR satırın dönemi bugünün ayından önceyse GECİKTİ'dir; gün sayısı dönemin son
/// gününden bugüne geçen gündür (2026-11 dönemi 1 Aralık'ta 1, 9 Aralık'ta 9). "Bugün" her zaman kurumun
/// takvimindeki gündür (<see cref="OrganizationClock.Today(TimeProvider)"/>); veritabanındaki toplamlar
/// aynı kuralı "dönem &lt; bu ayın ilk günü" olarak uygular. Spec 0031 (Req 6, değişmez 4): iptal edilmiş işin
/// tahsil edilmemiş satırı İPTAL'dir, GECİKTİ hesaplanmaz (gün yok); tahsil edilmiş satırı TAHSİL EDİLDİ kalır.
/// </summary>
public readonly record struct RevenueLineState(RevenueLineDisplayStatus Status, int? OverdueDays)
{
    /// <summary>AKTİF (ya da tamamlanmış) işin satırı.</summary>
    public static RevenueLineState Of(RevenueLineStatus status, Period period, DateOnly today) =>
        Of(status, period, today, JobStatus.Active);

    /// <summary>Satırın görünen durumu, işinin durumuyla (spec 0031).</summary>
    public static RevenueLineState Of(
        RevenueLineStatus status,
        Period period,
        DateOnly today,
        JobStatus jobStatus
    )
    {
        if (status == RevenueLineStatus.Collected)
        {
            return new(RevenueLineDisplayStatus.Collected, null);
        }

        if (jobStatus == JobStatus.Cancelled)
        {
            return new(RevenueLineDisplayStatus.Cancelled, null);
        }

        return IsOverdue(period, today)
            ? new(RevenueLineDisplayStatus.Overdue, today.DayNumber - period.LastDay.DayNumber)
            : new(RevenueLineDisplayStatus.Pending, null);
    }

    /// <summary>Dönem bugünün ayından önce mi (kurum takvimi).</summary>
    public static bool IsOverdue(Period period, DateOnly today) => period < Period.FromDate(today);
}
