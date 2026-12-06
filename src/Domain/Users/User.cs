using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Users;

/// <summary>Kurumun kullanıcısı. E-posta sistem genelinde tektir (giriş kurumlar arası aramadır, ADR-0006).</summary>
public sealed class User : ITenantOwned
{
    public const int EmailMaxLength = 256;
    public const int FullNameMaxLength = 200;

    private User(
        Guid id,
        Guid organizationId,
        string email,
        string fullName,
        string passwordHash,
        UserRole role,
        DateTimeOffset createdAt
    )
    {
        Id = id;
        OrganizationId = organizationId;
        Email = email;
        FullName = fullName;
        PasswordHash = passwordHash;
        Role = role;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid OrganizationId { get; private set; }

    /// <summary>Normalize edilmiş (kırpılmış, küçük harf, invariant) e-posta.</summary>
    public string Email { get; private set; }

    public string FullName { get; private set; }

    public string PasswordHash { get; private set; }

    public UserRole Role { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static User Create(
        Guid organizationId,
        string email,
        string fullName,
        string passwordHash,
        UserRole role,
        DateTimeOffset now
    )
    {
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("Kurum kimliği boş olamaz.", nameof(organizationId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(fullName);
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        var normalizedEmail = NormalizeEmail(email);
        if (normalizedEmail.Length > EmailMaxLength)
        {
            throw new ArgumentException("E-posta çok uzun.", nameof(email));
        }

        return new User(
            Guid.CreateVersion7(now),
            organizationId,
            normalizedEmail,
            fullName.Trim(),
            passwordHash,
            role,
            now
        );
    }

    /// <summary>E-posta karşılaştırması kültürden bağımsızdır (tr-TR "I" tuzağı).</summary>
    public static string NormalizeEmail(string email)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        return email.Trim().ToLowerInvariant();
    }
}
