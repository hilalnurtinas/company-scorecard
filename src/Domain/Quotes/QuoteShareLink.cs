using System.Security.Cryptography;
using System.Text;
using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Quotes;

/// <summary>Müşteri bağlantısının durumu (spec 0029 Req 2, 3, 5): zamanla "süresi doldu" olur; geri alma kalıcıdır.</summary>
public enum QuoteShareLinkStatus
{
    Active,
    Expired,
    Revoked,
}

/// <summary>
/// Müşteri teklif bağlantısı (spec 0029, ADR-0010): teklifin bir gönderilmiş sürümüne bağlı, 30 gün geçerli, tahmin
/// edilemez bağlantı. Bağlantının yalnız SHA-256 özeti saklanır; bağlantı yalnız oluşturma yanıtında görünür.
/// "Yeni bağlantı" eski kaydı geri alır ve yeni bir kayıt açar (teklif başına tek etkin bağlantı, Req 3).
/// </summary>
public sealed class QuoteShareLink : ITenantOwned
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    /// <summary>Bağlantı uzunluğu: 32 bayt (256 bit) rastgele, base64url (spec 0029 Req 2).</summary>
    public const int TokenBytes = 32;

    private QuoteShareLink() { }

    public Guid Id { get; private set; }

    public Guid OrganizationId { get; private set; }

    public Guid QuoteId { get; private set; }

    /// <summary>Bağlantının bağlı olduğu gönderilmiş sürüm (R0, R1, …).</summary>
    public int RevisionNo { get; private set; }

    /// <summary>Bağlantının SHA-256 özeti (küçük harf hex).</summary>
    public string TokenHash { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public QuoteShareLinkStatus StatusAt(DateTimeOffset now) =>
        RevokedAt is not null ? QuoteShareLinkStatus.Revoked
        : now >= ExpiresAt ? QuoteShareLinkStatus.Expired
        : QuoteShareLinkStatus.Active;

    /// <summary>Yeni bağlantı (bağlantı yalnız dönüş değerinde).</summary>
    public static (QuoteShareLink Link, string Token) Create(
        Guid organizationId,
        Guid quoteId,
        int revisionNo,
        Guid createdBy,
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

        if (createdBy == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(createdBy));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(revisionNo);
        var token = NewToken();
        var link = new QuoteShareLink
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = organizationId,
            QuoteId = quoteId,
            RevisionNo = revisionNo,
            TokenHash = Hash(token),
            CreatedAt = now,
            CreatedBy = createdBy,
            ExpiresAt = now + Lifetime,
        };
        return (link, token);
    }

    /// <summary>Geri alma (Req 3): kalıcıdır; zaten geri alınmış bağlantı değişmez.</summary>
    public void Revoke(DateTimeOffset now)
    {
        RevokedAt ??= now;
    }

    /// <summary>Bağlantının özeti: SHA-256, küçük harf hex.</summary>
    public static string Hash(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    private static string NewToken() =>
        Convert
            .ToBase64String(RandomNumberGenerator.GetBytes(TokenBytes))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
