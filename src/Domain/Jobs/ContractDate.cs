namespace CompanyScorecard.Domain.Jobs;

/// <summary>Sözleşme tarihinin neden kabul edilmediği (alan mesajı seçimi için; değer içermez).</summary>
public enum ContractDateError
{
    /// <summary>Kurumun bugününden ileri.</summary>
    Future = 1,

    /// <summary>Bugünden 24 takvim ayı öncesinden eski.</summary>
    TooOld,
}

/// <summary>
/// Teklifsiz işin sözleşme tarihi kuralı (spec 0036 Req 3, AC-3): bugünden ileri olamaz; bugünden 24 takvim ayı
/// öncesinden eski olamaz. Alt sınır bugünden 24 ay geri gidilerek bulunur; ayda o gün yoksa ayın son günüdür
/// (<see cref="DateOnly.AddMonths"/> kırpar: 29.02.2028 → 28.02.2026). Bugün ve alt sınır kabul edilir. "Bugün" kurumun
/// saat dilimine göredir (çağıran verir).
/// </summary>
public static class ContractDate
{
    /// <summary>Sözleşme tarihinin bugünden en fazla geri gidebileceği takvim ayı.</summary>
    public const int MaxMonthsBack = 24;

    /// <summary>Kabul edilen en eski sözleşme tarihi.</summary>
    public static DateOnly Floor(DateOnly today) => today.AddMonths(-MaxMonthsBack);

    /// <summary>Kurala uymuyorsa nedeni; uygunsa <c>null</c>.</summary>
    public static ContractDateError? Validate(DateOnly date, DateOnly today) =>
        date > today ? ContractDateError.Future
        : date < Floor(today) ? ContractDateError.TooOld
        : null;
}
