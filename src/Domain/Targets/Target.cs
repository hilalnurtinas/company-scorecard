using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Targets;

/// <summary>
/// Hedef (spec 0015, BR-10): bir yılın ay hedefi (sıra 1–12) ya da elle çeyrek hedefi (sıra 1–4); v1
/// metriği tahsil edilen gelirdir. Tutar pozitif ve kuruşsuzdur (<see cref="TargetAmount"/>); kaldırılan
/// hedefin kaydı kalır, tutarı boşalır (tarihçe ona bağlıdır, aynı dönem yeniden konabilir). Kurum, yıl,
/// kapsam ve sıra benzersizdir. Her değişiklik bir <see cref="TargetChange"/> üretir; aynı değer değişiklik
/// sayılmaz. Çeyrek ve yıl toplamları burada tutulmaz, <see cref="TargetRollup"/> hesaplar (değişmez 4).
/// İyimser kilit <see cref="Version"/> (<c>xmin</c>).
/// </summary>
public sealed class Target : ITenantOwned
{
    public const int QuarterCount = 4;

    public const int MonthsPerQuarter = 3;

    private Target() { }

    public Guid Id { get; private init; }

    public Guid OrganizationId { get; private init; }

    public int Year { get; private init; }

    public TargetScope Scope { get; private init; }

    /// <summary>Ayda 1–12, çeyrekte 1–4.</summary>
    public int Index { get; private init; }

    /// <summary>Kuruşsuz hedef; kaldırılmışsa yok.</summary>
    public decimal? Amount { get; private set; }

    public DateTimeOffset CreatedAt { get; private init; }

    public uint Version { get; private set; }

    /// <summary>Dönemin (çeyrekte son ayının) ayı: geçmiş ay kuralı ve olay kaydının dönemi buna bakar.</summary>
    public Period LastPeriod => LastPeriodOf(Year, Scope, Index);

    /// <summary>Sıra kapsama uygun mu (ay 1–12, çeyrek 1–4) ve yıl dönem aralığında mı.</summary>
    public static bool IsValidPeriod(int year, TargetScope scope, int index) =>
        year is >= Period.MinYear and <= Period.MaxYear
        && scope switch
        {
            TargetScope.Month => index is >= 1 and <= 12,
            TargetScope.Quarter => index is >= 1 and <= QuarterCount,
            _ => false,
        };

    /// <summary>Ayda kendi ayı, çeyrekte son ayı (3., 6., 9., 12. ay).</summary>
    public static Period LastPeriodOf(int year, TargetScope scope, int index)
    {
        if (!IsValidPeriod(year, scope, index))
        {
            throw new ArgumentOutOfRangeException(nameof(index), "Hedef dönemi geçersiz.");
        }

        return new Period(year, scope == TargetScope.Month ? index : index * MonthsPerQuarter);
    }

    /// <summary>
    /// Geçmiş dönem (BR-12, spec 0015 Req 9): ayda dönem, çeyrekte son ayı <paramref name="today"/>'in
    /// ayından önce. <paramref name="today"/> kurumun takvimindeki gündür.
    /// </summary>
    public static bool IsPastPeriod(int year, TargetScope scope, int index, DateOnly today) =>
        LastPeriodOf(year, scope, index) < Period.FromDate(today);

    public bool IsPastPeriod(DateOnly today) => IsPastPeriod(Year, Scope, Index, today);

    /// <summary>Henüz tutarı olmayan hedef kaydı: ilk <see cref="Set"/> ile değer alır.</summary>
    public static Target New(
        Guid organizationId,
        int year,
        TargetScope scope,
        int index,
        DateTimeOffset now
    )
    {
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("Kurum kimliği boş olamaz.", nameof(organizationId));
        }

        if (!IsValidPeriod(year, scope, index))
        {
            throw new ArgumentOutOfRangeException(nameof(index), "Hedef dönemi geçersiz.");
        }

        return new Target
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = organizationId,
            Year = year,
            Scope = scope,
            Index = index,
            CreatedAt = now,
        };
    }

    /// <summary>
    /// Hedefi koyar ya da değiştirir. Aynı değer değişiklik değildir: <c>null</c> döner, hiçbir şey değişmez
    /// (spec 0015 Req 7). Aksi hâlde tarihçe satırı döner (eski değer yoksa "konuldu").
    /// </summary>
    public TargetChange? Set(TargetAmount amount, Guid userId, DateOnly today, DateTimeOffset now)
    {
        // default(TargetAmount) (0) yalnız ayrıştırmadan geçmemiş değerdir.
        if (TargetAmount.Validate(amount.Value) is not null)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Hedef tutarı geçersiz.");
        }

        if (Amount == amount.Value)
        {
            return null;
        }

        var change = TargetChange.Of(this, Amount, amount.Value, userId, today, now);
        Amount = amount.Value;
        return change;
    }

    /// <summary>Hedefi kaldırır; hedef yoksa <c>null</c> (kaldırılacak bir şey yok).</summary>
    public TargetChange? Remove(Guid userId, DateOnly today, DateTimeOffset now)
    {
        if (Amount is null)
        {
            return null;
        }

        var change = TargetChange.Of(this, Amount, null, userId, today, now);
        Amount = null;
        return change;
    }
}
