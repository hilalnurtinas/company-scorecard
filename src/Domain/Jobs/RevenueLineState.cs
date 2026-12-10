using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Jobs;

/// <summary>Satırın görünen durumu (BR-7): BEKLİYOR · GECİKTİ · TAHSİL EDİLDİ.</summary>
public enum RevenueLineDisplayStatus
{
    Pending = 1,
    Overdue = 2,
    Collected = 3,
}

/// <summary>
/// Satırın görünen durumu ve gecikme günü (BR-7; spec 0012 Req 2, plan R3) — saf, tek kaynak. GECİKTİ
/// saklanmaz: BEKLİYOR satırın dönemi bugünün ayından önceyse GECİKTİ'dir; gün sayısı dönemin son
/// gününden bugüne geçen gündür (2026-11 dönemi 1 Aralık'ta 1, 9 Aralık'ta 9). "Bugün" her zaman kurumun
/// takvimindeki gündür (<see cref="OrganizationClock.Today(TimeProvider)"/>); veritabanındaki toplamlar
/// aynı kuralı "dönem &lt; bu ayın ilk günü" olarak uygular.
/// </summary>
public readonly record struct RevenueLineState(RevenueLineDisplayStatus Status, int? OverdueDays)
{
    public static RevenueLineState Of(RevenueLineStatus status, Period period, DateOnly today)
    {
        if (status == RevenueLineStatus.Collected)
        {
            return new(RevenueLineDisplayStatus.Collected, null);
        }

        return IsOverdue(period, today)
            ? new(RevenueLineDisplayStatus.Overdue, today.DayNumber - period.LastDay.DayNumber)
            : new(RevenueLineDisplayStatus.Pending, null);
    }

    /// <summary>Dönem bugünün ayından önce mi (kurum takvimi).</summary>
    public static bool IsOverdue(Period period, DateOnly today) => period < Period.FromDate(today);
}
