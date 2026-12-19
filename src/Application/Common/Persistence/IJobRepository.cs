using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;

namespace CompanyScorecard.Application.Common.Persistence;

/// <summary>
/// Kiracı filtresine tabi iş erişimi (Jobs modülü; spec 0011). Numara kurum sayacının atomik artırılmasıyla
/// ve iş eklemesiyle aynı transaction'da verilir (plan R6); açık bir zincir transaction'ı
/// (<see cref="IChainTransaction"/>) varsa ona katılır. Bir teklif için ikinci iş eklenemez: eşzamanlı
/// ikinci kazanma <c>QuoteConcurrencyConflictException</c> olarak döner.
/// </summary>
public interface IJobRepository
{
    /// <summary>
    /// Kurumun iş sayacını atomik artırır, yeni numarayla <paramref name="create"/>'i çağırır ve işi
    /// satırlarıyla yazar. Yazma düşerse artırma da geri alınır (numara atlanmaz).
    /// </summary>
    Task<Job> AddWithNextNumberAsync(
        Guid organizationId,
        Func<JobNumber, Job> create,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Teklifin işi, satırları dönem ve oluşma sırasıyla (bölünmüş satırlar ayrı; spec 0012 Req 14); iş yoksa
    /// ya da başka kurumunsa <c>null</c>.
    /// </summary>
    Task<JobView?> GetByQuoteIdAsync(Guid quoteId, CancellationToken cancellationToken);

    /// <summary>
    /// İşin görünümü iş kimliğiyle (<see cref="GetByQuoteIdAsync"/> ile aynı içerik); geçiş yanıtları teklifsiz işte de
    /// okunur (spec 0036 plan R3). İş yoksa ya da başka kurumunsa <c>null</c>.
    /// </summary>
    Task<JobView?> GetViewByIdAsync(Guid jobId, CancellationToken cancellationToken);

    /// <summary>
    /// Spec 0037 (iş paneli): işin görünümü (<see cref="GetViewByIdAsync"/> ile aynı içerik), müşteri unvanı, teklif kimliği
    /// ve numarası (yalnız tekliften açılan işte; teklife sol birleşim — teklifsiz iş de okunur) ve konu (yalnız teklifsiz
    /// işte). Kiracı süzgeçli, izlenmez; iş yoksa ya da başka kurumunsa <c>null</c>.
    /// </summary>
    Task<JobDetailView?> GetDetailByIdAsync(Guid jobId, CancellationToken cancellationToken);

    /// <summary>
    /// Spec 0037 Req 7 (plan R2): işin kendi olayları eskiden yeniye (<c>OccurredAt</c>, <c>Sequence</c>), yapanın adıyla
    /// (e-posta yok): varlık iş olan açılış, sonlandırma, tamamlama ve iptal olayları ile varlık işin teklifi olan kazanma
    /// olayı. Tahsilat, bölme ve geri alma olayları yoktur. Kiracı süzgeçli, izlenmez; başka kurumun işinde boş liste.
    /// </summary>
    Task<IReadOnlyList<JobEventView>> ListEventsAsync(
        Guid jobId,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Geçiş için iş (izlenir) ve tüm satırları (spec 0031); yoksa ya da başka kurumunsa <c>null</c>. Açık bir zincir
    /// transaction'ına katılır.
    /// </summary>
    Task<Job?> GetForUpdateAsync(Guid jobId, CancellationToken cancellationToken);

    /// <summary>
    /// İşi, kullanıcının açtığı <paramref name="expectedVersion"/> sürümüne karşı kaydeder (olay aynı kayıtta); arada
    /// başkası işi değiştirmişse ya da eşzamanlı bir satır işlemi tamamlamayı geçersiz kılmışsa hiçbir şey yazılmaz
    /// (<c>JobConcurrencyConflictException</c>).
    /// </summary>
    Task UpdateAsync(Job job, uint expectedVersion, CancellationToken cancellationToken);

    /// <summary>
    /// Spec 0034 (plan R2): işin tahsilatı geri alınmış (salt ekleme geri alma kaydı olan) satırlarının en büyük dönemi;
    /// yoksa <c>null</c>. Geri alma kaydı Collections'ındır, yalnız okunur; kiracı süzgeçli, izlenmez, yazmaz. Açık bir
    /// zincir transaction'ına katılır.
    /// </summary>
    Task<Domain.Common.Period?> GetLastReversedPeriodAsync(
        Guid jobId,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Spec 0033 (plan R2): oturumun kurumunda planı <paramref name="horizon"/>'u kapsamayan (son satırının dönemi
    /// ondan önce olan) AKTİF süresiz işlerin kimlikleri; kısmi indeksli ucuz sorgu, izlenmez, yazmaz. Spec 0034:
    /// sonlandırılmış iş listelenmez.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListOpenEndedDueAsync(
        Domain.Common.Period horizon,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Spec 0033 (plan R4): açık transaction içinde AKTİF süresiz işin satırını kilitler (commit'e kadar; eşzamanlı
    /// uzatma bekler) ve işi tüm satırlarıyla kilit altında yeniden okur (izlenir). İş yoksa, başka kurumunsa, artık
    /// AKTİF değilse ya da sonlandırılmışsa (spec 0034 plan R3) <c>null</c>. Açık transaction yoksa istisna.
    /// </summary>
    Task<Job?> LockOpenEndedForExtensionAsync(Guid jobId, CancellationToken cancellationToken);

    /// <summary>
    /// Spec 0033: uzatılan işi (yeni satırlar ve artan sözleşme tutarı) tek kayıtta yazar; açık transaction'a katılır.
    /// </summary>
    Task SaveOpenEndedExtensionAsync(Job job, CancellationToken cancellationToken);

    /// <summary>İşi ve satırlarını izlemeden çıkarır (uzatma bittikten ya da düştükten sonra; istek temiz başlar).</summary>
    void Detach(Job job);
}

/// <summary>
/// İşin okuma görünümü (izlenmez). Spec 0031: sürüm (iyimser kilit), kapanış günü, kapatanın adı (kiracı filtreli
/// birleşim; e-posta yok) ve iptal gerekçesi. Spec 0033: saklanan aylık bedel (yalnız süresizde). Spec 0034: son ay,
/// sonlandırma günü ve sonlandıranın adı (yalnız sonlandırılmış süresizde).
/// </summary>
public sealed record JobView(
    Guid Id,
    string Number,
    JobStatus Status,
    decimal ContractAmount,
    DateOnly WonDate,
    AllocationTemplate Template,
    int Installments,
    Domain.Common.Period StartPeriod,
    IReadOnlyList<RevenueLineView> Lines,
    uint Version,
    DateOnly? ClosedOn,
    string? ClosedByName,
    string? CancelReason,
    decimal? MonthlyAmount = null,
    Domain.Common.Period? EndedPeriod = null,
    DateOnly? EndedOn = null,
    string? EndedByName = null
);

/// <summary>
/// İş panelinin okuma görünümü (spec 0037): iş, müşteri unvanı ve kaynak — tekliften açılan işte teklif kimliği ve numarası,
/// teklifsiz işte konu (spec 0036).
/// </summary>
public sealed record JobDetailView(
    JobView Job,
    string CustomerTitle,
    Guid? QuoteId,
    string? QuoteNumber,
    string? Subject
);

/// <summary>
/// İş düzeyindeki olay (spec 0037 Req 7): tür, zaman, yapanın adı; kazanmada teklif numarası, sonlandırmada son ay.
/// Gerekçe yoktur (spec 0031 Req 11).
/// </summary>
public sealed record JobEventView(
    EventLogType Type,
    DateTimeOffset OccurredAt,
    string UserName,
    string? QuoteNumber,
    Domain.Common.Period? EndPeriod
);

/// <summary>
/// Gelir planı satırının okuma görünümü: saklanan durum (GECİKTİ ve gün sayısı Application'da
/// <c>RevenueLineState</c> ile hesaplanır; spec 0012 Req 14).
/// </summary>
public sealed record RevenueLineView(
    Guid Id,
    Domain.Common.Period Period,
    decimal Amount,
    RevenueLineStatus Status
);
