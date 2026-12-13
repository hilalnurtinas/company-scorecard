using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Quotes;

/// <summary>
/// Müşteri kararı (spec 0030): müşterinin, teklif bağlantısından bağlı sürüme verdiği onay ya da red. Sürüm başına
/// tektir ve salt eklemedir (docs/domain.md değişmez 3): yalnız <see cref="Create"/> ile oluşur; değiştiren metot ve
/// dışarıya açık setter yoktur. Teklif durumunu değiştirmez (Req 5). Ad soyad ve gerekçe kişisel/ticari veridir
/// (Req 10): olay kaydına ve loglara girmez.
/// </summary>
public sealed class CustomerDecision : ITenantOwned
{
    /// <summary>Ad soyadın en çok uzunluğu (kırpıldıktan sonra; Req 2).</summary>
    public const int NameMaxLength = 100;

    /// <summary>Red gerekçesinin en çok uzunluğu (kırpıldıktan sonra; Req 2).</summary>
    public const int ReasonMaxLength = 500;

    private CustomerDecision() { }

    public Guid Id { get; private init; }

    public Guid OrganizationId { get; private init; }

    public Guid QuoteId { get; private init; }

    /// <summary>Kararın verildiği (bağlantının bağlı olduğu) sürüm.</summary>
    public int RevisionNo { get; private init; }

    /// <summary>Kararın verildiği bağlantı (yalnız kimlik; bağlantı ve özeti değil).</summary>
    public Guid ShareLinkId { get; private init; }

    public CustomerDecisionKind Kind { get; private init; }

    /// <summary>Kararı verenin beyan ettiği ad soyad (kırpılmış, 1–100, kontrol karakteri yok).</summary>
    public string Name { get; private init; } = string.Empty;

    /// <summary>Red gerekçesi (kırpılmış, en çok 500); onayda ve boş gerekçede yok.</summary>
    public string? Reason { get; private init; }

    /// <summary>Karar zamanı: sunucu saati (enjekte edilen <see cref="TimeProvider"/>).</summary>
    public DateTimeOffset DecidedAt { get; private init; }

    /// <summary>Ad soyad kuralı (Req 2): kırpılmış hali 1–100 karakter ve kontrol karakteri (satır sonu dahil) yok.</summary>
    public static bool IsValidName(string? name)
    {
        var trimmed = name?.Trim();
        return !string.IsNullOrEmpty(trimmed)
            && trimmed.Length <= NameMaxLength
            && !trimmed.Any(char.IsControl);
    }

    /// <summary>
    /// Gerekçe kuralı (Req 2): isteğe bağlı; kırpılmış hali en çok 500 karakter. Satır sonu ve sekme dışındaki kontrol
    /// karakterleri (ör. NUL; veritabanı metni kabul etmez) reddedilir (review 1 L-2).
    /// </summary>
    public static bool IsValidReason(string? reason) =>
        reason is null
        || (reason.Trim().Length <= ReasonMaxLength && !reason.Any(IsForbiddenInReason));

    private static bool IsForbiddenInReason(char c) =>
        char.IsControl(c) && c is not ('\n' or '\r' or '\t');

    /// <summary>Gerekçe: kırpılır; yalnız boşluktan oluşan gerekçe yok sayılır.</summary>
    public static string? NormalizeReason(string? reason) =>
        string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

    /// <summary>
    /// Yeni karar. Onayda gerekçe alınmaz (Req 2). Kurallara uymayan girdi <see cref="ArgumentException"/> atar;
    /// ileti girilen değeri içermez (Req 10).
    /// </summary>
    public static CustomerDecision Create(
        Guid organizationId,
        Guid quoteId,
        int revisionNo,
        Guid shareLinkId,
        CustomerDecisionKind kind,
        string? name,
        string? reason,
        DateTimeOffset now
    )
    {
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("Kurum kimliği boş olamaz.", nameof(organizationId));
        }

        if (quoteId == Guid.Empty)
        {
            throw new ArgumentException("Teklif kimliği boş olamaz.", nameof(quoteId));
        }

        if (shareLinkId == Guid.Empty)
        {
            throw new ArgumentException("Bağlantı kimliği boş olamaz.", nameof(shareLinkId));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(revisionNo);
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), "Karar türü bilinmiyor.");
        }

        if (!IsValidName(name))
        {
            throw new ArgumentException("Ad soyad geçersiz.", nameof(name));
        }

        if (kind == CustomerDecisionKind.Approved && reason is not null)
        {
            throw new ArgumentException("Onayda gerekçe alınmaz.", nameof(reason));
        }

        if (!IsValidReason(reason))
        {
            throw new ArgumentException("Gerekçe geçersiz.", nameof(reason));
        }

        return new CustomerDecision
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = organizationId,
            QuoteId = quoteId,
            RevisionNo = revisionNo,
            ShareLinkId = shareLinkId,
            Kind = kind,
            Name = name!.Trim(),
            Reason = NormalizeReason(reason),
            DecidedAt = now,
        };
    }
}
