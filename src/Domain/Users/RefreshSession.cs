using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Users;

/// <summary>Bir yenileme denemesinin sonucu (spec 0039 Req 2, 5; ADR-0014).</summary>
public enum RefreshOutcome
{
    /// <summary>Güncel token geldi: yeni token verildi, eskisi "döndürülmüş" olarak tutuldu.</summary>
    Rotated,

    /// <summary>Bir önceki token tolerans penceresinde geldi: yeni token yok, zincir değişmez (eşzamanlı sekmeler).</summary>
    Grace,

    /// <summary>Bir önceki token tolerans penceresinden sonra geldi: zincirin tamamı iptal edildi (çalınma belirtisi).</summary>
    ReuseRevoked,

    /// <summary>Zincir iptal edilmiş, süresi dolmuş ya da token zincirin değil: istek reddedilir.</summary>
    Invalid,
}

/// <summary>
/// Oturum zinciri (spec 0039, ADR-0014): girişle başlar, her yenilemede token döner. Yalnız token özetleri tutulur
/// (SHA-256); IP, tarayıcı bilgisi ve e-posta tutulmaz (Req 11). Ömür: 12 saat hareketsizlik, girişten en çok 7 gün
/// (mutlak sınır zincirle taşınır). Bir önceki token döndürülmesinden sonraki 30 saniye içinde gelirse tolerans, sonra
/// gelirse zincirin tamamı iptal edilir.
/// </summary>
public sealed class RefreshSession : ITenantOwned
{
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromHours(12);

    public static readonly TimeSpan AbsoluteLifetime = TimeSpan.FromDays(7);

    public static readonly TimeSpan ReuseGrace = TimeSpan.FromSeconds(30);

    /// <summary>Token özeti: SHA-256, küçük harf hex (64 karakter).</summary>
    public const int TokenHashLength = 64;

    private RefreshSession() { }

    /// <summary>Zincir kimliği.</summary>
    public Guid Id { get; private set; }

    public Guid OrganizationId { get; private set; }

    public Guid UserId { get; private set; }

    /// <summary>Zincirin başladığı andaki oturum sürümü (spec 0024): sürüm değiştiyse zincir geçersizdir.</summary>
    public int SessionVersion { get; private set; }

    /// <summary>Güncel token'ın özeti.</summary>
    public string TokenHash { get; private set; } = string.Empty;

    /// <summary>Bir önceki (döndürülmüş) token'ın özeti; ilk yenilemeden önce yok.</summary>
    public string? PreviousTokenHash { get; private set; }

    /// <summary>Son döndürülme anı (tolerans penceresi buradan sayılır).</summary>
    public DateTimeOffset? RotatedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Güncel token'ın verildiği an (hareketsizlik buradan sayılır).</summary>
    public DateTimeOffset LastUsedAt { get; private set; }

    /// <summary>Girişten 7 gün sonra: zincir boyunca değişmez.</summary>
    public DateTimeOffset AbsoluteExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    /// <summary>İyimser kilit (xmin): eşzamanlı iki döndürmeden yalnız biri yazılır.</summary>
    public uint Version { get; private set; }

    /// <summary>Girişte yeni zincir.</summary>
    public static RefreshSession Start(
        Guid organizationId,
        Guid userId,
        int sessionVersion,
        string tokenHash,
        DateTimeOffset now
    )
    {
        // timestamptz yalnız UTC ofseti yazar (Known traps); saat kaynağı ne verirse versin UTC'ye çevrilir.
        now = now.ToUniversalTime();
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("Kurum kimliği boş olamaz.", nameof(organizationId));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        EnsureHash(tokenHash);
        return new RefreshSession
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = organizationId,
            UserId = userId,
            SessionVersion = sessionVersion,
            TokenHash = tokenHash,
            CreatedAt = now,
            LastUsedAt = now,
            AbsoluteExpiresAt = now + AbsoluteLifetime,
        };
    }

    public bool IsRevoked => RevokedAt is not null;

    /// <summary>Güncel token'ın geçerli olduğu son an: hareketsizlik ve mutlak sınırın erkeni.</summary>
    public DateTimeOffset CurrentTokenExpiresAt =>
        LastUsedAt + IdleTimeout < AbsoluteExpiresAt ? LastUsedAt + IdleTimeout : AbsoluteExpiresAt;

    /// <summary>Zincir bu anda açık mı (iptal edilmemiş, mutlak ve hareketsizlik sınırı içinde).</summary>
    public bool IsOpenAt(DateTimeOffset now) => !IsRevoked && now < CurrentTokenExpiresAt;

    /// <summary>
    /// Gelen token özetiyle yenileme. <paramref name="newTokenHash"/> yalnız <see cref="RefreshOutcome.Rotated"/>
    /// sonucunda zincire yazılır.
    /// </summary>
    public RefreshOutcome Use(string presentedHash, string newTokenHash, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(presentedHash);
        EnsureHash(newTokenHash);
        now = now.ToUniversalTime();
        if (IsRevoked || now >= AbsoluteExpiresAt)
        {
            return RefreshOutcome.Invalid;
        }

        if (string.Equals(presentedHash, TokenHash, StringComparison.Ordinal))
        {
            if (now >= LastUsedAt + IdleTimeout)
            {
                return RefreshOutcome.Invalid;
            }

            PreviousTokenHash = TokenHash;
            RotatedAt = now;
            TokenHash = newTokenHash;
            LastUsedAt = now;
            return RefreshOutcome.Rotated;
        }

        if (
            PreviousTokenHash is not null
            && RotatedAt is { } rotatedAt
            && string.Equals(presentedHash, PreviousTokenHash, StringComparison.Ordinal)
        )
        {
            if (now - rotatedAt <= ReuseGrace)
            {
                return RefreshOutcome.Grace;
            }

            RevokedAt = now;
            return RefreshOutcome.ReuseRevoked;
        }

        return RefreshOutcome.Invalid;
    }

    /// <summary>Çıkış, rol değişikliği, erişim kapatma: zincir kapanır. Zaten kapalıysa <c>false</c>.</summary>
    public bool Revoke(DateTimeOffset now)
    {
        now = now.ToUniversalTime();
        if (IsRevoked)
        {
            return false;
        }

        RevokedAt = now;
        return true;
    }

    private static void EnsureHash(string tokenHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);
        if (tokenHash.Length != TokenHashLength)
        {
            throw new ArgumentException(
                "Token özeti 64 karakterlik SHA-256 olmalı.",
                nameof(tokenHash)
            );
        }
    }
}
