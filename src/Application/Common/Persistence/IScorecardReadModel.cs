using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Application.Common.Persistence;

/// <summary>
/// Karnenin salt okunur, kiracı filtresine tabi okumaları (Scorecard; spec 0016, mimari yasak 4): yalnız
/// okuma metotları vardır — ekleyen, değiştiren, silen ya da kaydeden metot yoktur. Tanım birliği (plan R1):
/// açık hat, bu ayın gerçekleşmesi ve geciken tahsilat, ay hedefi ve aylık gerçekleşme sahibi modülün
/// okumasına devredilir (Quotes, Collections, Targets); yeni tanımlar yalnız planlı gelir ve geçmiş ay
/// işaretidir. Hiçbir sonuç saklanmaz (değişmez 4).
/// </summary>
public interface IScorecardReadModel
{
    /// <summary>Açık teklifler (GÖNDERİLDİ ve REVİZYONDA; spec 0007 Req 9): Teklif Hattı özetinin okuması.</summary>
    Task<IReadOnlyList<OpenQuote>> GetOpenQuotesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Bu ayın gerçekleşmesi ve GECİKTİ satırlar (spec 0012 Req 4): İş ve Gelir Planı özetinin okuması.
    /// </summary>
    Task<CollectionSummaryView> GetCollectionSummaryAsync(
        Period currentMonth,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// <paramref name="from"/>–<paramref name="to"/> (dahil) aylarının ay hedefleri (kaldırılmamış; elle çeyrek
    /// hedefi değil) ve aylık gerçekleşmesi (tahsilat tarihinin ayı, BR-9): Hedefler ekranının yıl okuması.
    /// Hedefi ya da tahsilatı olmayan ay sözlükte yoktur.
    /// </summary>
    Task<ScorecardMonthsData> GetMonthsAsync(
        Period from,
        Period to,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Planlı gelir (spec 0016 Req 9): <paramref name="from"/>–<paramref name="to"/> (dahil) dönemli BEKLİYOR
    /// gelir planı satırlarının dönem başına kuruşlu toplamı. Satırı olmayan dönem sözlükte yoktur.
    /// </summary>
    Task<IReadOnlyDictionary<Period, decimal>> GetPendingTotalsAsync(
        Period from,
        Period to,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Geçmiş ay düzeltmesi yazılmış aylar (spec 0016 Req 8, BR-12): geçmiş ay işaretli tahsilat ve tahsilatı
    /// geri alma olayında tahsilat tarihinin ayı, ay hedefi değişikliğinde hedefin dönemi; yalnız
    /// <paramref name="from"/>–<paramref name="to"/> (dahil). Bölme ve elle çeyrek hedefi sayılmaz.
    /// Gider ekleme, değiştirme ve silmede (spec 0020 CB-4) giderin ayı ve değiştirmede eski ayı, yalnız olayın
    /// oluştuğu aydan ve <paramref name="to"/>'dan önceyse.
    /// </summary>
    Task<IReadOnlySet<Period>> GetPastMonthChangedPeriodsAsync(
        Period from,
        Period to,
        CancellationToken cancellationToken
    );

    /// <summary>Kurumda en az bir teklif, iş ya da konmuş (kaldırılmamış) hedef var mı (spec 0016 Req 11).</summary>
    Task<bool> HasAnyDataAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Bir ayın giderleri, o ayda etkin tekrar kuralları, gideri olan ve atlanan kurallar (spec 0020): Giderler
    /// ekranının ay verisiyle aynı tanım (<see cref="IExpenseRepository.GetMonthAsync"/>'e devredilir).
    /// </summary>
    Task<ExpenseMonthData> GetExpenseMonthAsync(Period period, CancellationToken cancellationToken);
}

/// <summary>Ayların ay hedefleri ve gerçekleşmesi; kuruşlu.</summary>
public sealed record ScorecardMonthsData(
    IReadOnlyDictionary<Period, decimal> Targets,
    IReadOnlyDictionary<Period, decimal> Actuals
);
