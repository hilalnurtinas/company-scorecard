using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Jobs;

/// <summary>
/// Tahsilatı geri alma kaydı (spec 0013 Req 7): satıra bağlı, salt eklemedir — yalnız
/// <see cref="RevenueLine.ReverseCollection"/> ile oluşur; değiştiren metot ve dışarıya açık setter yoktur.
/// Gerekçe ve geri alınan tahsilatın notu (kişisel bilgi olabilir) olay kaydına girmez, burada saklanır;
/// "Tahsilat geri alındı" olayı bu kayda <c>RelatedEntityId</c> ile bağlanır. Geri alınan tutar ve tahsilat
/// tarihi geri almadan önceki hâlidir. Kayıt anında koruyucu ve veritabanı tetikleyicisi güncellemeyi
/// reddeder; veritabanı silmeyi de reddeder, tek istisna kurum silme yolu (ADR-0007, spec 0018).
/// </summary>
public sealed class CollectionReversal : ITenantOwned
{
    private CollectionReversal() { }

    public Guid Id { get; private init; }

    public Guid OrganizationId { get; private init; }

    /// <summary>Tahsilatı geri alınan satır.</summary>
    public Guid RevenueLineId { get; private init; }

    /// <summary>Geri alma gerekçesi (kırpılmış; en çok 500 karakter).</summary>
    public string Reason { get; private init; } = string.Empty;

    /// <summary>Geri alınan tahsilatın notu (girilmemişse yok).</summary>
    public string? CollectedNote { get; private init; }

    /// <summary>Geri alınan tutar: satırın tahsil edilmiş tutarı (satır tutarı değişmez).</summary>
    public decimal Amount { get; private init; }

    /// <summary>Geri alınan tahsilatın tarihi; gerçekleşmesi düşen ay bu tarihin ayıdır (BR-9).</summary>
    public DateOnly CollectedDate { get; private init; }

    /// <summary>Geri alan kullanıcı.</summary>
    public Guid ReversedBy { get; private init; }

    /// <summary>Geri alma zamanı: sunucu saati (enjekte edilen <see cref="TimeProvider"/>).</summary>
    public DateTimeOffset ReversedAt { get; private init; }

    internal static CollectionReversal Of(
        RevenueLine line,
        DateOnly collectedDate,
        string reason,
        Guid userId,
        DateTimeOffset now
    ) =>
        new()
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = line.OrganizationId,
            RevenueLineId = line.Id,
            Reason = reason,
            CollectedNote = line.CollectedNote,
            Amount = line.Amount,
            CollectedDate = collectedDate,
            ReversedBy = userId,
            ReversedAt = now,
        };
}
