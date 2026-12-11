using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Targets;

/// <summary>Tarihçe satırının türü: konuldu (eski değer yok), değişti, kaldırıldı (yeni değer yok).</summary>
public enum TargetChangeKind
{
    Set = 1,
    Changed,
    Removed,
}

/// <summary>
/// Hedef tarihçesi satırı (spec 0015 Req 8, BR-11): ay ve elle çeyrek hedefinin her koyma, değiştirme ve
/// kaldırması; eski ve yeni değer, geçmiş ay düzeltmesi işareti (BR-12), kim ve ne zaman. Salt eklemedir
/// (değişmez 3): yalnız <see cref="Target.Set"/> ve <see cref="Target.Remove"/> ile oluşur; değiştiren
/// metot ve dışarıya açık setter yoktur. Gerekçe ya da serbest metin tutmaz. Kayıt anında koruyucu ve
/// veritabanı tetikleyicisi güncellemeyi ve silmeyi reddeder; tek istisna kurum silme yolu (ADR-0007,
/// spec 0018).
/// </summary>
public sealed class TargetChange : ITenantOwned
{
    private TargetChange() { }

    public Guid Id { get; private init; }

    /// <summary>Ekleme sırası (veritabanı üretir); tarihçe oluş sırasıyla okunur.</summary>
    public long Sequence { get; private init; }

    public Guid OrganizationId { get; private init; }

    /// <summary>Değişen hedef.</summary>
    public Guid TargetId { get; private init; }

    /// <summary>Eski değer; hedef ilk kez (ya da kaldırıldıktan sonra yeniden) konulduğunda yok.</summary>
    public decimal? PreviousAmount { get; private init; }

    /// <summary>Yeni değer; kaldırmada yok.</summary>
    public decimal? Amount { get; private init; }

    /// <summary>Geçmiş ay düzeltmesi (BR-12): dönem (çeyrekte son ayı) değişiklik anında bu aydan önce.</summary>
    public bool PastMonthCorrection { get; private init; }

    /// <summary>Değiştiren kullanıcı.</summary>
    public Guid ChangedBy { get; private init; }

    /// <summary>Değişiklik zamanı: sunucu saati (enjekte edilen <see cref="TimeProvider"/>).</summary>
    public DateTimeOffset ChangedAt { get; private init; }

    public TargetChangeKind Kind =>
        PreviousAmount is null ? TargetChangeKind.Set
        : Amount is null ? TargetChangeKind.Removed
        : TargetChangeKind.Changed;

    internal static TargetChange Of(
        Target target,
        decimal? previous,
        decimal? amount,
        Guid userId,
        DateOnly today,
        DateTimeOffset now
    )
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        return new TargetChange
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = target.OrganizationId,
            TargetId = target.Id,
            PreviousAmount = previous,
            Amount = amount,
            PastMonthCorrection = target.IsPastPeriod(today),
            ChangedBy = userId,
            ChangedAt = now,
        };
    }
}
