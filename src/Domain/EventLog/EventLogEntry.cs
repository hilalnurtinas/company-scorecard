using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.Domain.EventLog;

/// <summary>
/// Olay kaydı satırı (docs/domain.md, EventLog; spec 0007 Req 7). Salt eklemedir (değişmez 3): yalnız
/// fabrika metotlarıyla oluşur; değiştiren metot ve dışarıya açık setter yoktur. Kayıt anında koruyucu
/// ve veritabanı tetikleyicisi güncelleme/silmeyi ayrıca reddeder (plan R1). Ek bilgi yalnız kod ve
/// tarihtir: açıklama metinleri (kişisel bilgi olabilir) buraya girmez.
/// </summary>
public sealed class EventLogEntry : ITenantOwned
{
    /// <summary>Teklif olaylarının varlık türü.</summary>
    public const string QuoteEntityType = "quote";

    public const int EntityTypeMaxLength = 32;

    private EventLogEntry() { }

    public Guid Id { get; private init; }

    /// <summary>Ekleme sırası (veritabanı üretir); aynı andaki olayları sıralar.</summary>
    public long Sequence { get; private init; }

    public Guid OrganizationId { get; private init; }

    public string EntityType { get; private init; } = string.Empty;

    public Guid EntityId { get; private init; }

    public EventLogType Type { get; private init; }

    /// <summary>Eski durum; oluşturmada yok.</summary>
    public QuoteStatus? FromStatus { get; private init; }

    public QuoteStatus ToStatus { get; private init; }

    /// <summary>Seçilen tarih: gönderim ya da kapanış tarihi.</summary>
    public DateOnly? Date { get; private init; }

    /// <summary>Kayıp nedeni kodu (yalnız KAYBEDİLDİ).</summary>
    public LossReason? LossReason { get; private init; }

    /// <summary>Sürüm numarası: yalnız revizyon olaylarında (açılan ya da gönderilen sürüm).</summary>
    public int? RevisionNo { get; private init; }

    /// <summary>İşlemi yapan kullanıcı.</summary>
    public Guid UserId { get; private init; }

    /// <summary>İşlem zamanı: sunucu saati (enjekte edilen <see cref="TimeProvider"/>).</summary>
    public DateTimeOffset OccurredAt { get; private init; }

    /// <summary>Teklif oluşturuldu: yeni durum TASLAK.</summary>
    public static EventLogEntry QuoteCreated(Quote quote, Guid userId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(quote);
        return New(quote, EventLogType.Created, null, null, null, null, userId, now);
    }

    /// <summary>
    /// Teklif geçişi uygulandıktan sonra: tür ve yeni durum teklifin şimdiki durumundan, tarih gönderim ya
    /// da kapanış tarihinden, kayıp nedeni tekliften. Açıklama alınmaz. GÖNDERİLDİ → REVİZYONDA "revizyon
    /// açıldı" (yeni taslak sürümün numarası, tarih yok); REVİZYONDA → GÖNDERİLDİ "revizyon gönderildi"
    /// (gönderilen sürümün numarası ve gönderim tarihi) olur (spec 0008 Req 10).
    /// </summary>
    public static EventLogEntry QuoteTransitioned(
        Quote quote,
        QuoteStatus fromStatus,
        Guid userId,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(quote);
        if (!QuoteTransition.IsAllowed(fromStatus, quote.Status))
        {
            throw new InvalidOperationException("Olay, tanımlı bir geçişe karşılık gelmiyor.");
        }

        var (type, date, revisionNo) = (fromStatus, quote.Status) switch
        {
            (QuoteStatus.Sent, QuoteStatus.Revised) => (
                EventLogType.RevisionOpened,
                (DateOnly?)null,
                (int?)quote.DraftRevision!.RevisionNo
            ),
            (QuoteStatus.Revised, QuoteStatus.Sent) => (
                EventLogType.RevisionSent,
                quote.LastSentDate,
                quote.CurrentRevisionNo
            ),
            (_, QuoteStatus.Sent) => (EventLogType.Sent, quote.SentDate, null),
            (_, QuoteStatus.Lost) => (EventLogType.Lost, quote.ClosedDate, null),
            (_, QuoteStatus.Abandoned) => (EventLogType.Abandoned, quote.ClosedDate, null),
            _ => throw new InvalidOperationException("Geçiş olayı türü bilinmiyor."),
        };
        return New(quote, type, fromStatus, date, quote.LossReason, revisionNo, userId, now);
    }

    private static EventLogEntry New(
        Quote quote,
        EventLogType type,
        QuoteStatus? fromStatus,
        DateOnly? date,
        LossReason? lossReason,
        int? revisionNo,
        Guid userId,
        DateTimeOffset now
    )
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        return new EventLogEntry
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = quote.OrganizationId,
            EntityType = QuoteEntityType,
            EntityId = quote.Id,
            Type = type,
            FromStatus = fromStatus,
            ToStatus = quote.Status,
            Date = date,
            LossReason = lossReason,
            RevisionNo = revisionNo,
            UserId = userId,
            OccurredAt = now,
        };
    }
}
