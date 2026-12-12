using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Expenses;

/// <summary>
/// Seçilebilir aylar (spec 0019 Req 1, 4, 6): geçen yılın Ocak ayından gelecek yılın Aralık ayına kadar —
/// kurumun takvimindeki bugüne göre. Gider tarihi ve kuralın bitiş ayı da bu aralıktadır.
/// </summary>
public static class ExpensePeriods
{
    public static Period From(DateOnly today) => new(today.Year - 1, 1);

    public static Period To(DateOnly today) => new(today.Year + 1, 12);

    public static bool IsSelectable(Period period, DateOnly today) =>
        period >= From(today) && period <= To(today);

    /// <summary>Geçmiş ay (BR-12): ay <paramref name="today"/>'in ayından önce.</summary>
    public static bool IsPast(Period period, DateOnly today) => period < Period.FromDate(today);
}
