using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;

namespace CompanyScorecard.Application.Common.Persistence;

/// <summary>
/// Kiracı filtresine tabi gelir planı satırı erişimi (Collections modülü; spec 0012, plan R2). Liste ve
/// özet veritabanında toplanır (plan R3, R8); GECİKTİ saklanmaz — süzgeç ve toplamlar "BEKLİYOR ve dönem
/// &lt; bu ayın ilk günü" kuralıyla hesaplanır. Tahsilat: <see cref="GetForUpdateAsync"/> ile izlenen satır,
/// kısmi tahsilatta <see cref="Add"/> ile kalan satır, <see cref="UpdateAsync"/> ile sürüm denetimli kayıt
/// (aynı kayıtta kalan satır ve olaylar; açık bir zincir transaction'ı varsa ona katılır). Sürüm
/// uyuşmazlığı <c>RevenueLineConcurrencyConflictException</c> olarak döner. İş, teklif ve müşteri yalnız
/// okunur.
/// </summary>
public interface IRevenueLineRepository
{
    public const int PageSize = 50;

    /// <summary>
    /// Süzgeç ve aramayla eşleşen satırlar: dönem artan, eşitlikte iş sırası, aynı işte oluşma sırası;
    /// sayfa başına <see cref="PageSize"/>. <paramref name="foldedSearch"/> <c>CustomerText.Fold</c> ile
    /// katlanmış arama metnidir; iş numarasının ve müşterinin arama anahtarında aranır.
    /// <paramref name="currentMonth"/> kurumun takvimindeki bu aydır (GECİKTİ süzgeci). Kurumun tüm satır
    /// sayısı ayrıca döner.
    /// </summary>
    Task<RevenueLinePageResult> ListAsync(
        RevenueLineFilter filter,
        string? foldedSearch,
        int page,
        Period currentMonth,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Özet (tek sorgu, süzgeçten bağımsız): tahsilat tarihi <paramref name="currentMonth"/>'ta olan
    /// tahsilatlar (BR-9), GECİKTİ (BEKLİYOR, dönem &lt; bu ay) ve bekleyen (BEKLİYOR, dönem ≥ bu ay)
    /// satırların toplamı ve sayısı, kuruşuyla. Spec 0031: iptal edilmiş işin satırları geciken ve bekleyene girmez.
    /// </summary>
    Task<CollectionSummaryView> GetSummaryAsync(
        Period currentMonth,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Satırın ayrıntısı (iş, müşteri, teklif, kaydeden adı); yoksa ya da başka kurumunsa <c>null</c>. Teklife sol
    /// birleşim: teklifsiz işin satırı da okunur (spec 0036 plan R5).
    /// </summary>
    Task<RevenueLineDetailView?> GetDetailAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Satırın olayları, eskiden yeniye, işlemi yapanın adıyla: satırın kendi olayları ve satırı ilgili
    /// varlık olarak anan bölme olayı (bölünerek oluşan satır); geri alma olayında geri alma kaydının
    /// gerekçesiyle (spec 0013). Spec 0031: satırın işinin geçiş olayları (iş numarasıyla). Spec 0036: teklifsiz işin
    /// açılış olayı (iş numarasıyla).
    /// </summary>
    Task<IReadOnlyList<RevenueLineEventView>> ListEventsAsync(
        Guid id,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Tahsilat için satır (izlenir), işinin numarası ve kazanma tarihi; yoksa ya da başka kurumunsa
    /// <c>null</c>.
    /// </summary>
    Task<CollectableLine?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Kısmi tahsilattan kalan satırı, tahsil edilen satırla birlikte yazılmak üzere ekler.</summary>
    void Add(RevenueLine remainder);

    /// <summary>
    /// Tahsilatı geri alma kaydını (spec 0013), geri alınan satır ve olayla birlikte yazılmak üzere ekler. Salt
    /// eklemedir: değiştiren ya da silen bir metot yoktur.
    /// </summary>
    void AddReversal(CollectionReversal reversal);

    /// <summary>
    /// Satırı, kullanıcının açtığı <paramref name="expectedVersion"/> sürümüne karşı kaydeder (kalan satır ve
    /// olaylar aynı kayıtta); arada başkası kaydetmişse hiçbir şey yazılmaz.
    /// </summary>
    Task UpdateAsync(RevenueLine line, uint expectedVersion, CancellationToken cancellationToken);

    /// <summary>
    /// Bekleyen eklemeleri (ör. bölme olayı) yazar; olaylar eklenme sırasıyla sıralansın diye tahsilat
    /// kaydından sonra ayrı yazılır (aynı zincir transaction'ında).
    /// </summary>
    Task SaveAsync(CancellationToken cancellationToken);
}

/// <summary>Liste süzgeci (spec 0012 Req 3).</summary>
public enum RevenueLineFilter
{
    /// <summary>BEKLİYOR ve GECİKTİ (varsayılan).</summary>
    Open = 1,
    Overdue,
    Collected,
    All,
}

/// <summary>Liste satırı (izlenmez); görünen durum Application'da hesaplanır.</summary>
public sealed record RevenueLineListView(
    Guid Id,
    string JobNumber,
    string CustomerTitle,
    Period Period,
    decimal Amount,
    RevenueLineStatus Status,
    DateOnly? CollectedDate,
    JobStatus JobStatus
);

public sealed record RevenueLinePageResult(
    IReadOnlyList<RevenueLineListView> Items,
    int Total,
    int OrganizationTotal
);

/// <summary>Özetin kuruşlu toplamları ve sayıları.</summary>
public sealed record CollectionSummaryView(
    decimal CollectedTotal,
    int CollectedCount,
    decimal OverdueTotal,
    int OverdueCount,
    decimal PendingTotal,
    int PendingCount
);

/// <summary>
/// Satır ayrıntısı (izlenmez). Spec 0036: teklifsiz işte teklif kimliği ve numarası yok, konu var; tekliften açılan işte
/// konu yok (konusu teklifindedir). <see cref="WonDate"/> teklifsiz işte sözleşme tarihidir. Spec 0037: satırın işi
/// (<see cref="JobId"/>; iş paneli bağlantısı).
/// </summary>
public sealed record RevenueLineDetailView(
    Guid Id,
    Guid JobId,
    string JobNumber,
    string CustomerTitle,
    Guid? QuoteId,
    string? QuoteNumber,
    string? Subject,
    DateOnly WonDate,
    Period Period,
    decimal Amount,
    RevenueLineStatus Status,
    DateOnly? CollectedDate,
    string? Note,
    string? CollectedByName,
    DateTimeOffset? CollectedAt,
    uint Version,
    JobStatus JobStatus
);

/// <summary>
/// Satır olayı: tür, varlık ve ilgili varlık (bölmenin yönü için), tutarlar, dönem, tarih, geçmiş ay
/// işareti, işlem zamanı ve kullanıcı adı. Geri alma olayında gerekçe olay kaydından değil, ilgili varlık
/// olan geri alma kaydından okunur (spec 0013 Req 7, 8).
/// </summary>
public sealed record RevenueLineEventView(
    EventLogType Type,
    Guid EntityId,
    Guid? RelatedEntityId,
    decimal? Amount,
    decimal? RemainingAmount,
    Period? Period,
    DateOnly? Date,
    bool? PastMonthCorrection,
    DateTimeOffset OccurredAt,
    string UserName,
    string? Reason,
    // Bölme olayında yeni (kalan) satırın bugünkü tutarı (spec 0013 Req 2; review round 1 F-1).
    decimal? RelatedLineAmount = null,
    // İş geçişi olayında işin numarası (spec 0031 Req 11).
    string? JobNumber = null
);

/// <summary>
/// Tahsil edilecek satır (izlenir) ve işinin numarası, kazanma tarihi ve durumu (yalnız okunur; spec 0031: kapalı
/// işte tahsilat ve geri alma yok). Spec 0036: <see cref="IsDirect"/> teklifsiz iş — <see cref="WonDate"/> sözleşme
/// tarihidir (alt sınır mesajı için).
/// </summary>
public sealed record CollectableLine(
    RevenueLine Line,
    string JobNumber,
    DateOnly WonDate,
    JobStatus JobStatus
)
{
    public bool IsDirect { get; init; }
}
