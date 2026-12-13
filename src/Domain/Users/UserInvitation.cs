using System.Security.Cryptography;
using System.Text;
using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Users;

/// <summary>Davetin durumu (spec 0024 Req 2, 4): zamanla "süresi doldu" olur; kabul ve geri alma kalıcıdır.</summary>
public enum InvitationStatus
{
    Pending,
    Expired,
    Accepted,
    Revoked,
}

/// <summary>
/// Kullanıcı daveti (spec 0024 Req 3–5). Bağlantının yalnız SHA-256 özeti saklanır; bağlantı yalnız oluşturma ve
/// yenileme yanıtında görünür. Ad, e-posta ve rol kabulde kullanıcıya geçer.
/// </summary>
public sealed class UserInvitation : ITenantOwned
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    /// <summary>Bağlantı uzunluğu: 32 bayt (256 bit) rastgele, base64url.</summary>
    public const int TokenBytes = 32;

    private UserInvitation() { }

    public Guid Id { get; private set; }

    public Guid OrganizationId { get; private set; }

    /// <summary>Normalize edilmiş e-posta (<see cref="User.NormalizeEmail"/>).</summary>
    public string Email { get; private set; } = string.Empty;

    public string FullName { get; private set; } = string.Empty;

    public UserRole Role { get; private set; }

    /// <summary>Bağlantının SHA-256 özeti (küçük harf hex).</summary>
    public string TokenHash { get; private set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; private set; }

    public Guid InvitedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? AcceptedAt { get; private set; }

    public Guid? AcceptedUserId { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    /// <summary>İyimser kilit (xmin).</summary>
    public uint Version { get; private set; }

    public InvitationStatus StatusAt(DateTimeOffset now) =>
        AcceptedAt is not null ? InvitationStatus.Accepted
        : RevokedAt is not null ? InvitationStatus.Revoked
        : now >= ExpiresAt ? InvitationStatus.Expired
        : InvitationStatus.Pending;

    /// <summary>Yeni davet ve bağlantısı (bağlantı yalnız dönüş değerinde).</summary>
    public static (UserInvitation Invitation, string Token) Create(
        Guid organizationId,
        string email,
        string fullName,
        UserRole role,
        Guid invitedBy,
        DateTimeOffset now
    )
    {
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("Kurum kimliği boş olamaz.", nameof(organizationId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrWhiteSpace(fullName);
        var token = NewToken();
        var invitation = new UserInvitation
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = organizationId,
            Email = User.NormalizeEmail(email),
            FullName = fullName.Trim(),
            Role = role,
            TokenHash = Hash(token),
            ExpiresAt = now + Lifetime,
            InvitedBy = invitedBy,
            CreatedAt = now,
        };
        return (invitation, token);
    }

    /// <summary>Yeni bağlantı: eskisi geçersizleşir, süre yeniden başlar (yalnız kabul/geri alınmamış davette).</summary>
    public string Renew(DateTimeOffset now)
    {
        EnsureOpen();
        var token = NewToken();
        TokenHash = Hash(token);
        ExpiresAt = now + Lifetime;
        return token;
    }

    public void Revoke(DateTimeOffset now)
    {
        EnsureOpen();
        RevokedAt = now;
    }

    /// <summary>Kabul: yalnız bekleyen (süresi dolmamış) davet.</summary>
    public void Accept(Guid userId, DateTimeOffset now)
    {
        if (StatusAt(now) != InvitationStatus.Pending)
        {
            throw new InvalidOperationException("Davet bekleyen durumda değil.");
        }

        AcceptedAt = now;
        AcceptedUserId = userId;
    }

    /// <summary>Bağlantının özeti: SHA-256, küçük harf hex.</summary>
    public static string Hash(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    private void EnsureOpen()
    {
        if (AcceptedAt is not null || RevokedAt is not null)
        {
            throw new InvalidOperationException(
                "Kabul edilmiş ya da geri alınmış davet değiştirilemez."
            );
        }
    }

    private static string NewToken() =>
        Convert
            .ToBase64String(RandomNumberGenerator.GetBytes(TokenBytes))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
