namespace CompanyScorecard.Domain.Targets;

/// <summary>Elle çeyrek hedefine göre ay toplamının yönü (spec 0015 Req 4).</summary>
public enum TargetDifferenceDirection
{
    /// <summary>Ay toplamı elle hedeften düşük.</summary>
    Lower = 1,

    /// <summary>Ay toplamı elle hedeften yüksek.</summary>
    Higher,
}

/// <summary>
/// Çeyreğin hesaplanan hedefi: ay hedefleri toplamı (hiç ay hedefi yoksa yok), elle hedef, gösterilen hedef
/// (elle varsa o, yoksa ay toplamı) ve elle hedef ile ay toplamı arasındaki farkın mutlak değeri ve yönü
/// (elle hedef ve ay hedefi varsa ve eşit değilse).
/// </summary>
public sealed record QuarterRollup(
    int Quarter,
    decimal? MonthsTotal,
    decimal? Manual,
    decimal? Target,
    decimal? Difference,
    TargetDifferenceDirection? Direction
);

/// <summary>Yılın hesaplanan hedefleri: dört çeyrek ve yıl (12 ay hedefinin toplamı).</summary>
public sealed record YearRollup(IReadOnlyList<QuarterRollup> Quarters, decimal? Year);

/// <summary>
/// Roll-up (BR-10, değişmez 4; spec 0015 Req 3–4): saf hesap, saklanmaz. Çeyrek hedefi elle hedef varsa
/// odur, yoksa o çeyreğin ay hedeflerinin toplamıdır; yıl hedefi her zaman 12 ay hedefinin toplamıdır (elle
/// çeyrek hedefleri yılı etkilemez). Hedefi olmayan ay toplama girmez; hiçbir ayında hedef olmayan çeyreğin
/// ve yılın toplamı yoktur (<c>null</c>, "—").
/// </summary>
public static class TargetRollup
{
    public const int MonthCount = 12;

    /// <param name="months">12 ay hedefi (Ocak → Aralık); yoksa <c>null</c>.</param>
    /// <param name="manualQuarters">4 elle çeyrek hedefi; yoksa <c>null</c>.</param>
    public static YearRollup Calculate(
        IReadOnlyList<decimal?> months,
        IReadOnlyList<decimal?> manualQuarters
    )
    {
        ArgumentNullException.ThrowIfNull(months);
        ArgumentNullException.ThrowIfNull(manualQuarters);
        if (months.Count != MonthCount)
        {
            throw new ArgumentException("12 ay hedefi beklenir.", nameof(months));
        }

        if (manualQuarters.Count != Target.QuarterCount)
        {
            throw new ArgumentException("4 çeyrek hedefi beklenir.", nameof(manualQuarters));
        }

        var quarters = Enumerable
            .Range(1, Target.QuarterCount)
            .Select(q =>
                Quarter(
                    q,
                    months.Skip((q - 1) * Target.MonthsPerQuarter).Take(Target.MonthsPerQuarter),
                    manualQuarters[q - 1]
                )
            )
            .ToList();
        return new YearRollup(quarters, Sum(months));
    }

    /// <summary>Var olan değerlerin toplamı; hiçbiri yoksa <c>null</c>.</summary>
    public static decimal? Sum(IEnumerable<decimal?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        decimal? total = null;
        foreach (var value in values)
        {
            if (value is { } v)
            {
                total = (total ?? 0m) + v;
            }
        }

        return total;
    }

    private static QuarterRollup Quarter(int quarter, IEnumerable<decimal?> months, decimal? manual)
    {
        var monthsTotal = Sum(months);
        decimal? difference = null;
        TargetDifferenceDirection? direction = null;
        if (manual is { } m && monthsTotal is { } t && m != t)
        {
            difference = Math.Abs(m - t);
            direction = t < m ? TargetDifferenceDirection.Lower : TargetDifferenceDirection.Higher;
        }

        return new QuarterRollup(
            quarter,
            monthsTotal,
            manual,
            manual ?? monthsTotal,
            difference,
            direction
        );
    }
}
