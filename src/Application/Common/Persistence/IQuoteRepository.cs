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
    /// Salt okuma için teklif ve sürümleri (izlenmez; kaydedilmez) — ör. kazanma önizlemesi (spec 0011
    /// review round 1 F-4).
    /// </summary>
    Task<Quote?> GetWithRevisionsAsync(Guid id, CancellationToken cancellationToken);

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
    /// Açık tekliflerin (<see cref="QuoteStatuses.Open"/>, REVİZYONDA dahil) geçerli (son gönderilmiş)
    /// sürüm tutarları ve ilk gönderim tarihleri (spec 0007, Req 9; spec 0008 Req 7, 8); taslak sürüm
    /// tutarı girmez. İsteğe bağlı müşteri süzgeci, arama ve durum süzgeci yok.
    /// </summary>
    Task<IReadOnlyList<OpenQuote>> ListOpenAsync(
        Guid? customerId,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Teklifin sürümleri, R0'dan başlayarak, teklifin durumuyla (spec 0008 Req 11); teklif yoksa ya da
    /// başka kurumunsa <c>null</c>.
    /// </summary>
    Task<QuoteRevisionsView?> ListRevisionsAsync(Guid quoteId, CancellationToken cancellationToken);

    /// <summary>
    /// Teklifin müşteri kararları, sürüm sırasıyla (spec 0030 Req 6): sürüm başına en çok bir. Ad soyad ve gerekçe
    /// yalnız panel ve müşteri sayfası içindir (Req 10).
    /// </summary>
    Task<IReadOnlyList<CustomerDecisionView>> ListDecisionsAsync(
        Guid quoteId,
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

    /// <summary>
    /// Toplu ekleme (spec 0022 Req 6): sayacı <paramref name="count"/> kadar tek adımda artırır, ardışık numaralarla
    /// <paramref name="create"/>'i çağırır ve teklifleri tek kayıtta ekler. Açık (zincir) transaction'a katılır,
    /// kendi transaction'ını açmaz: düşerse sayaç da geri alınır.
    /// </summary>
    Task<IReadOnlyList<Quote>> AddRangeWithNextNumbersAsync(
        Guid organizationId,
        int year,
        int count,
        Func<IReadOnlyList<QuoteNumber>, IReadOnlyList<Quote>> create,
        CancellationToken cancellationToken
    );

    /// <summary>İzlenen (yeni eklenmiş) tekliflerin değişikliklerini tek kayıtta yazar (toplu gönderim).</summary>
    Task SaveTrackedAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Olası tekrar anahtarları (spec 0022 Req 5): kurumun bütün tekliflerinin güncel sürümünden müşteri, normalleşmiş
    /// konu, tutar ve teklif tarihi → teklif numarası (ilk bulunan).
    /// </summary>
    Task<IReadOnlyDictionary<QuoteDuplicateKey, string>> ListDuplicateKeysAsync(
        CancellationToken cancellationToken
    );
}

/// <summary>Olası tekrar anahtarı: müşteri, normalleşmiş konu, tutar, teklif tarihi.</summary>
public sealed record QuoteDuplicateKey(
    Guid CustomerId,
    string Subject,
    decimal Amount,
    DateOnly QuoteDate
);

/// <summary>
/// Teklifin geçerli sürümüyle okuma görünümü (spec 0008 Req 7): konu, tutar, geçerlilik, not ve
/// <see cref="SentDate"/> geçerli (son gönderilmiş; TASLAK'ta R0) sürümdendir. <see cref="FirstSentDate"/>
/// ilk gönderim (yaş). REVİZYONDA'da taslak sürümün numarası ve tutarı ayrıca verilir. Spec 0011:
/// kazanılmış teklifte işin numarası (<see cref="JobNumber"/>; Jobs'tan yalnız okunur). Spec 0030: teklif GÖNDERİLDİ
/// iken geçerli sürümün müşteri kararı (<see cref="CustomerDecision"/>; yalnız tür, ad yok).
/// </summary>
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
    DateOnly? FirstSentDate,
    DateOnly? ClosedDate,
    LossReason? LossReason,
    string? ClosingNote,
    int? DraftRevisionNo,
    decimal? DraftAmount,
    string? JobNumber,
    CustomerDecisionKind? CustomerDecision = null
);

public sealed record QuotePageResult(IReadOnlyList<QuoteView> Items, int Total);

/// <summary>Açık teklif: geçerli tutar (kuruşuyla) ve ilk gönderim tarihi.</summary>
public sealed record OpenQuote(decimal Amount, DateOnly SentDate);

/// <summary>Teklifin durumu ve sürümleri (numara sırasıyla).</summary>
public sealed record QuoteRevisionsView(
    QuoteStatus Status,
    IReadOnlyList<QuoteRevisionView> Revisions
);

/// <summary>Müşteri kararının görünümü (spec 0030): tür, sürüm, ad soyad, gerekçe (yalnız red, varsa), zaman.</summary>
public sealed record CustomerDecisionView(
    CustomerDecisionKind Kind,
    int RevisionNo,
    string Name,
    string? Reason,
    DateTimeOffset DecidedAt
);

/// <summary>Sürümün salt okunur görünümü.</summary>
public sealed record QuoteRevisionView(
    int RevisionNo,
    string Subject,
    decimal Amount,
    DateOnly QuoteDate,
    DateOnly? ValidUntil,
    string? Note,
    DateOnly? SentDate
);
