using CompanyScorecard.Domain.Targets;

namespace CompanyScorecard.Application.Common.Persistence;

/// <summary>
/// Kiracı filtresine tabi hedef erişimi (Targets modülü; spec 0015). Yıl okuması hedefleri ve seçili ile
/// önceki yılın aylık gerçekleşmesini döner: gerçekleşme TAHSİL EDİLDİ satırların tahsilat tarihinin ayına
/// göre toplamıdır (BR-9; geri alınan tahsilat BEKLİYOR'dur, sayılmaz) ve yalnız okunur (değişmez 1).
/// Yazma: <see cref="GetForUpdateAsync"/> ile izlenen hedef, <see cref="Add"/> ile ilk kez konan hedef,
/// <see cref="AddChange"/> ile tarihçe satırı (salt ekleme; silen ya da değiştiren metot yok),
/// <see cref="SaveAsync"/> ile sürüm denetimli kayıt (aynı kayıtta tarihçe ve olay; açık zincir
/// transaction'ına katılır). Sürüm uyuşmazlığı ve aynı dönemin eşzamanlı ilk konması
/// <c>TargetConcurrencyConflictException</c> olarak döner.
/// </summary>
public interface ITargetRepository
{
    /// <summary>Yılın hedef kayıtları (tutarı kaldırılmış olanlar dahil) ve iki yılın aylık gerçekleşmesi.</summary>
    Task<TargetYearData> GetYearAsync(int year, CancellationToken cancellationToken);

    /// <summary>Hedefin tarihçesi, oluş sırasıyla, değiştirenin adıyla.</summary>
    Task<IReadOnlyList<TargetHistoryView>> ListHistoryAsync(
        Guid targetId,
        CancellationToken cancellationToken
    );

    /// <summary>Dönemin hedef kaydı (izlenir); hiç konmamışsa <c>null</c>.</summary>
    Task<Target?> GetForUpdateAsync(
        int year,
        TargetScope scope,
        int index,
        CancellationToken cancellationToken
    );

    /// <summary>İlk kez konan hedefi, tarihçe ve olayla birlikte yazılmak üzere ekler.</summary>
    void Add(Target target);

    /// <summary>Tarihçe satırını hedefle birlikte yazılmak üzere ekler (salt ekleme).</summary>
    void AddChange(TargetChange change);

    /// <summary>
    /// Hedefi kaydeder: var olan hedefte kullanıcının açtığı <paramref name="expectedVersion"/> sürümüne
    /// karşı, ilk kez konan hedefte (<c>null</c>) benzersiz dönem kısıtına karşı; arada başkası
    /// kaydetmişse hiçbir şey yazılmaz.
    /// </summary>
    Task SaveAsync(Target target, uint? expectedVersion, CancellationToken cancellationToken);
}

/// <summary>Hedef kaydı (izlenmez).</summary>
public sealed record TargetView(
    Guid Id,
    TargetScope Scope,
    int Index,
    decimal? Amount,
    uint Version
);

/// <summary>Bir ayın gerçekleşmesi: tahsilat tarihi o ayda olan tahsilatların kuruşlu toplamı.</summary>
public sealed record MonthlyActual(int Year, int Month, decimal Total);

/// <summary>Yılın hedef kayıtları ve seçili ile önceki yılın aylık gerçekleşmesi (tahsilatı olmayan ay yok).</summary>
public sealed record TargetYearData(
    IReadOnlyList<TargetView> Targets,
    IReadOnlyList<MonthlyActual> Actuals
);

/// <summary>Tarihçe satırı: eski ve yeni değer, geçmiş ay işareti, değiştirenin adı ve zaman.</summary>
public sealed record TargetHistoryView(
    decimal? PreviousAmount,
    decimal? Amount,
    bool PastMonthCorrection,
    string UserName,
    DateTimeOffset ChangedAt
);
