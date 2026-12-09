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
}

/// <summary>İşin okuma görünümü (izlenmez).</summary>
public sealed record JobView(
    Guid Id,
    string Number,
    JobStatus Status,
    decimal ContractAmount,
    DateOnly WonDate,
    AllocationTemplate Template,
    int Installments,
    Domain.Common.Period StartPeriod,
    IReadOnlyList<RevenueLineView> Lines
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
