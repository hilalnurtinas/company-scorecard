using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.Application.Common.Persistence;

/// <summary>
/// Kiracı filtresine tabi teklif erişimi: yalnız oturumdaki kurumun teklifleri görünür ve değişir.
/// Numara, sayacın atomik artırılmasıyla ve teklif eklemesiyle aynı transaction'da verilir (spec 0006,
/// plan R1). Sürüm uyuşmazlığı <c>QuoteConcurrencyConflictException</c> olarak döner.
/// </summary>
public interface IQuoteRepository
{
    public const int PageSize = 50;

    /// <summary>Okuma görünümü (müşteri unvanı ve sorumlu adıyla; izlenmez).</summary>
    Task<QuoteView?> GetViewAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Düzenleme için (sürümleriyle izlenir; <see cref="UpdateAsync"/> ile kaydedilir).</summary>
    Task<Quote?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Son değişiklik sırası (en yeni üstte; eşitlikte numara azalan), sayfa başına
    /// <see cref="PageSize"/>. <paramref name="foldedSearch"/> <c>CustomerText.Fold</c> ile katlanmış
    /// arama metnidir; teklif no + konu ve müşterinin arama anahtarında aranır.
    /// <paramref name="statuses"/> <c>null</c> ise tüm durumlar (spec 0007, Req 10).
    /// </summary>
    Task<QuotePageResult> ListAsync(
        string? foldedSearch,
        Guid? customerId,
        IReadOnlyCollection<QuoteStatus>? statuses,
        int page,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Açık tekliflerin (<see cref="QuoteStatuses.Open"/>) geçerli tutarları ve gönderim tarihleri
    /// (spec 0007, Req 9); isteğe bağlı müşteri süzgeci, arama ve durum süzgeci yok.
    /// </summary>
    Task<IReadOnlyList<OpenQuote>> ListOpenAsync(
        Guid? customerId,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Kurumun <paramref name="year"/> sayacını tek transaction içinde atomik artırır, yeni numarayla
    /// <paramref name="create"/>'i çağırır ve teklifi ekler. Ekleme düşerse artırma da geri alınır
    /// (numara atlanmaz).
    /// </summary>
    Task<Quote> AddWithNextNumberAsync(
        Guid organizationId,
        int year,
        Func<QuoteNumber, Quote> create,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Teklifi (ve TASLAK sürümünü), kullanıcının açtığı <paramref name="expectedVersion"/> sürümüne
    /// karşı kaydeder; arada başkası kaydetmişse hiçbir şey yazılmaz. Her kayıt teklif satırını da
    /// günceller (sürüm ve son değişiklik anı ilerler).
    /// </summary>
    Task UpdateAsync(Quote quote, uint expectedVersion, CancellationToken cancellationToken);
}

/// <summary>Teklifin geçerli sürümüyle okuma görünümü.</summary>
public sealed record QuoteView(
    Guid Id,
    string Number,
    int RevisionNo,
    QuoteStatus Status,
    Guid CustomerId,
    string CustomerTitle,
    string Subject,
    decimal Amount,
    DateOnly QuoteDate,
    DateOnly? ValidUntil,
    Guid AssigneeId,
    string AssigneeName,
    string? Note,
    DateTimeOffset UpdatedAt,
    uint Version,
    DateOnly? SentDate,
    DateOnly? ClosedDate,
    LossReason? LossReason,
    string? ClosingNote
);

public sealed record QuotePageResult(IReadOnlyList<QuoteView> Items, int Total);

/// <summary>Açık teklif: geçerli tutar (kuruşuyla) ve gönderim tarihi.</summary>
public sealed record OpenQuote(decimal Amount, DateOnly SentDate);
