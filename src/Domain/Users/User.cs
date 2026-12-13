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

    /// <summary>Erişim açık mı (spec 0024 Req 7). Kapalı kullanıcı giriş yapamaz; kayıtları korunur.</summary>
    public bool IsActive { get; private set; } = true;

    /// <summary>
    /// Oturum sürümü (spec 0024 Req 8): token bunu taşır; rol değişince ya da erişim kapanınca artar ve eski token'lar
    /// bir sonraki istekte reddedilir.
    /// </summary>
    public int SessionVersion { get; private set; } = 1;

    /// <summary>İyimser kilit (xmin; spec 0024 Req 11).</summary>
    public uint Version { get; private set; }

    /// <summary>Rolü değiştirir; aynı rolse hiçbir şey yapmaz (<c>false</c>). Oturum sürümü artar.</summary>
    public bool ChangeRole(UserRole role)
    {
        if (!IsActive)
        {
            throw new InvalidOperationException("Erişimi kapalı kullanıcının rolü değiştirilemez.");
        }

        if (role == Role)
        {
            return false;
        }

        Role = role;
        SessionVersion++;
        return true;
    }

    /// <summary>Erişimi kapatır; zaten kapalıysa <c>false</c>. Oturum sürümü artar.</summary>
    public bool Deactivate()
    {
        if (!IsActive)
        {
            return false;
        }

        IsActive = false;
        SessionVersion++;
        return true;
    }

    /// <summary>Erişimi önceki rolüyle açar; zaten açıksa <c>false</c>.</summary>
    public bool Reactivate()
    {
        if (IsActive)
        {
            return false;
        }

        IsActive = true;
        SessionVersion++;
        return true;
    }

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
