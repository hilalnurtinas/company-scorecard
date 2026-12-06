using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Customers;

/// <summary>
/// Hafif müşteri kartı (spec 0005). Alanlar saklanmadan önce düzeltilir (Req 2); unvan kurum içinde
/// <see cref="TitleKey"/> ile benzersizdir (Req 3). Silinmez, arşivlenmez (Req 6).
/// </summary>
public sealed class Customer : ITenantOwned
{
    public const int TitleMaxLength = 200;
    public const int ContactNameMaxLength = 100;
    public const int EmailMaxLength = 254;
    public const int PhoneMaxLength = 30;
    public const int PhoneMinDigits = 7;
    public const int MaxTags = 10;
    public const int TagMaxLength = 30;

    private Customer() { }

    public Guid Id { get; private set; }

    public Guid OrganizationId { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public string? ContactName { get; private set; }

    public string? Email { get; private set; }

    public string? Phone { get; private set; }

    public string[] Tags { get; private set; } = [];

    /// <summary>Kurum içi benzersizlik anahtarı (<see cref="CustomerText.TitleKey"/>).</summary>
    public string TitleKey { get; private set; } = string.Empty;

    /// <summary>Arama anahtarı (<see cref="CustomerText.SearchKey"/>).</summary>
    public string SearchKey { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>İyimser kilit sürümü (PostgreSQL <c>xmin</c>); veritabanı üretir.</summary>
    public uint Version { get; private set; }

    public static Customer Create(
        Guid organizationId,
        string title,
        string? contactName,
        string? email,
        string? phone,
        IEnumerable<string?>? tags,
        DateTimeOffset now
    )
    {
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("Kurum kimliği boş olamaz.", nameof(organizationId));
        }

        var customer = new Customer
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = organizationId,
            CreatedAt = now,
        };
        customer.Apply(title, contactName, email, phone, tags, now);
        return customer;
    }

    public void Update(
        string title,
        string? contactName,
        string? email,
        string? phone,
        IEnumerable<string?>? tags,
        DateTimeOffset now
    ) => Apply(title, contactName, email, phone, tags, now);

    /// <summary>
    /// Alanları düzeltir ve sınırları denetler. Asıl kullanıcı doğrulaması Application'daki
    /// doğrulayıcıdadır; buradaki istisna son savunmadır. Mesajlar değeri içermez (KVKK).
    /// </summary>
    private void Apply(
        string title,
        string? contactName,
        string? email,
        string? phone,
        IEnumerable<string?>? tags,
        DateTimeOffset now
    )
    {
        var normalizedTitle = CustomerText.Normalize(title);
        if (normalizedTitle.Length is 0 or > TitleMaxLength)
        {
            throw new ArgumentException("Unvan 1–200 karakter olmalı.", nameof(title));
        }

        var normalizedContact = CustomerText.NormalizeOptional(contactName);
        if (normalizedContact is { Length: > ContactNameMaxLength })
        {
            throw new ArgumentException("Yetkili kişi çok uzun.", nameof(contactName));
        }

        var normalizedEmail = CustomerText.NormalizeOptional(email);
        if (normalizedEmail is not null && !CustomerText.IsValidEmail(normalizedEmail))
        {
            throw new ArgumentException("E-posta geçersiz.", nameof(email));
        }

        var normalizedPhone = CustomerText.NormalizeOptional(phone);
        if (normalizedPhone is not null && !CustomerText.IsValidPhone(normalizedPhone))
        {
            throw new ArgumentException("Telefon geçersiz.", nameof(phone));
        }

        var normalizedTags = CustomerText.NormalizeTags(tags);
        if (normalizedTags.Length > MaxTags)
        {
            throw new ArgumentException("Etiket sayısı sınırı aşıldı.", nameof(tags));
        }

        if (normalizedTags.Any(t => t.Length > TagMaxLength))
        {
            throw new ArgumentException("Etiket çok uzun.", nameof(tags));
        }

        Title = normalizedTitle;
        ContactName = normalizedContact;
        Email = normalizedEmail;
        Phone = normalizedPhone;
        Tags = normalizedTags;
        TitleKey = CustomerText.TitleKey(normalizedTitle);
        SearchKey = CustomerText.SearchKey(normalizedTitle, normalizedContact, normalizedTags);
        UpdatedAt = now;
    }
}
