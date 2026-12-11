using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Scorecard;

/// <summary>
/// Karnenin saf hesapları (spec 0016 Req 2, 7, 9, 10; BR-15, hassas alan 2, 7): hedef kartının oranı, kalanı
/// ve aşılan tutarı; projeksiyonun farkı ve yönü; grafik ve projeksiyon pencereleri. Hesap kuruşlu
/// <see cref="decimal"/> toplamlar üzerinden yapılır; gösterimde kuruşsuza <see cref="Whole"/> ile
/// (<see cref="MidpointRounding.AwayFromZero"/>) yuvarlanır. Oran aşağı yuvarlanır: %100 yalnız hedef
/// tutunca. Hiçbir değer saklanmaz (değişmez 4).
/// </summary>
public static class ScorecardMath
{
    /// <summary>Grafikte gösterilen ay sayısı: bu ay dahil son 6 ay.</summary>
    public const int ChartMonths = 6;

    /// <summary>Projeksiyondaki ay sayısı: bu aydan sonraki 3 ay.</summary>
    public const int ProjectionMonths = 3;

    /// <summary>
    /// Hedef kartı (Req 2): oran = gerçekleşme ÷ hedef × 100, aşağı yuvarlanmış tam sayı; gerçekleşme hedefin
    /// altındaysa kalan (hedef − gerçekleşme), üstündeyse aşılan (gerçekleşme − hedef); eşitse kalan 0,
    /// aşılan yok. Hedef yoksa oran, kalan ve aşılan yoktur. Hedef 0'dan büyüktür (spec 0015).
    /// </summary>
    public static ScorecardProgress Progress(decimal actual, decimal? target)
    {
        if (target is not { } goal)
        {
            return new ScorecardProgress(null, null, null);
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(goal, nameof(target));

        // Önce çarp, sonra böl: ara bölümde ondalık kesme olmaz.
        var ratio = Math.Floor(actual * 100m / goal);
        var percent = ratio > int.MaxValue ? int.MaxValue : (int)ratio;
        return actual > goal
            ? new ScorecardProgress(percent, null, actual - goal)
            : new ScorecardProgress(percent, goal - actual, null);
    }

    /// <summary>
    /// Projeksiyon farkı (Req 9): planlı gelir − hedef; yön eksik (altında), fazla (üstünde) ya da eşit, tutar
    /// farkın mutlak değeri (eşitse 0). Hedef yoksa fark yoktur (<c>null</c>).
    /// </summary>
    public static ScorecardDifference? Difference(decimal planned, decimal? target)
    {
        if (target is not { } goal)
        {
            return null;
        }

        return planned < goal
                ? new ScorecardDifference(ScorecardDifferenceDirection.Short, goal - planned)
            : planned > goal
                ? new ScorecardDifference(ScorecardDifferenceDirection.Over, planned - goal)
            : new ScorecardDifference(ScorecardDifferenceDirection.Equal, 0m);
    }

    /// <summary>
    /// Pencereler (Req 7, 9): <paramref name="today"/> kurumun takvimindeki gündür. Grafik: bu ay dahil son 6
    /// ay, eskiden yeniye; projeksiyon: bu aydan sonraki 3 ay. Yıl sınırı <see cref="Period.AddMonths"/> ile
    /// aşılır.
    /// </summary>
    public static ScorecardWindow Window(DateOnly today)
    {
        var thisMonth = Period.FromDate(today);
        return new ScorecardWindow(
            thisMonth,
            [
                .. Enumerable
                    .Range(0, ChartMonths)
                    .Select(i => thisMonth.AddMonths(i - ChartMonths + 1)),
            ],
            [.. Enumerable.Range(1, ProjectionMonths).Select(thisMonth.AddMonths)]
        );
    }

    /// <summary>Gösterim için kuruşsuz tutar: kuruşlu değerin <see cref="MidpointRounding.AwayFromZero"/> yuvarlaması.</summary>
    public static decimal Whole(decimal value) =>
        Math.Round(value, 0, MidpointRounding.AwayFromZero);
}

/// <summary>Hedef kartının oranı (aşağı yuvarlanmış), kalanı ve aşılan tutarı; kuruşlu.</summary>
public sealed record ScorecardProgress(int? Percent, decimal? Remaining, decimal? Exceeded);

/// <summary>Planlı gelirin hedefe göre yönü ve farkın mutlak değeri; kuruşlu.</summary>
public sealed record ScorecardDifference(ScorecardDifferenceDirection Direction, decimal Amount);

/// <summary>Planlı gelir hedefin altında (eksik), üstünde (fazla) ya da hedefe eşit.</summary>
public enum ScorecardDifferenceDirection
{
    Short = 1,
    Over = 2,
    Equal = 3,
}

/// <summary>Bu ay, grafiğin 6 ayı (eskiden yeniye) ve projeksiyonun 3 ayı.</summary>
public sealed record ScorecardWindow(
    Period ThisMonth,
    IReadOnlyList<Period> Months,
    IReadOnlyList<Period> Projection
);
