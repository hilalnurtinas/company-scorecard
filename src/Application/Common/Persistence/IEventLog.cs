using CompanyScorecard.Domain.EventLog;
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

    /// <summary>Varlığın olayları, eskiden yeniye; işlemi yapan kullanıcının adıyla.</summary>
    Task<IReadOnlyList<EventLogView>> ListForEntityAsync(
        string entityType,
        Guid entityId,
        CancellationToken cancellationToken
    );
}

/// <summary>Olay satırının okunan özeti: kod, tarih ve kullanıcı adı (açıklama metni yok).</summary>
public sealed record EventLogView(
    EventLogType Type,
    QuoteStatus? FromStatus,
    QuoteStatus ToStatus,
    DateOnly? Date,
    LossReason? LossReason,
    int? RevisionNo,
    DateTimeOffset OccurredAt,
    string UserName
);
