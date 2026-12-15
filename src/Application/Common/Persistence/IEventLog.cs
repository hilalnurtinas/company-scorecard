using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.Application.Common.Persistence;

/// <summary>
/// Salt ekleme olay kaydı (docs/architecture.md, EventLog; spec 0007 Req 7). Yalnız ekleme ve varlığa göre
/// okuma vardır; güncelleme ve silme yoktur. <see cref="Append"/> yazmaz: satır, durumu değiştiren
/// handler'ın kaydıyla aynı <c>SaveChanges</c>'te (tek transaction) yazılır — biri yazılamazsa ikisi de
/// yazılmaz. Kiracı filtresine tabidir.
/// </summary>
public interface IEventLog
{
    /// <summary>Satırı, durumu değiştiren kayıtla birlikte yazılmak üzere ekler.</summary>
    void Append(EventLogEntry entry);

    /// <summary>
    /// Teklifin olayları (varlık türü <c>quote</c>), eskiden yeniye; işlemi yapan kullanıcının adıyla.
    /// Gelir planı satırı olayları <c>IRevenueLineRepository.ListEventsAsync</c> ile okunur. Spec 0031: teklifin işinin
    /// geçiş olayları da (varlık türü <c>job</c>, ilgili varlık teklif).
    /// </summary>
    Task<IReadOnlyList<EventLogView>> ListForQuoteAsync(
        Guid quoteId,
        CancellationToken cancellationToken
    );
}

/// <summary>
/// Olay satırının okunan özeti: kod, tarih ve kullanıcı adı (açıklama metni yok); kazanma olayında iş
/// numarası, şablon ve taksit sayısı (spec 0011 Req 12); sonlandırma olayında son ay (spec 0034 Req 7).
/// </summary>
public sealed record EventLogView(
    EventLogType Type,
    QuoteStatus? FromStatus,
    QuoteStatus ToStatus,
    DateOnly? Date,
    LossReason? LossReason,
    int? RevisionNo,
    DateTimeOffset OccurredAt,
    string UserName,
    string? JobNumber,
    AllocationTemplate? AllocationTemplate,
    int? Installments,
    Domain.Common.Period? EndPeriod
);
