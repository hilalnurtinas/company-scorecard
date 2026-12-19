namespace CompanyScorecard.Application.Common.Notifications;

/// <summary>
/// Haftalık özet kapatma bağlantısının token'ı (spec 0038 Req 11, plan R7): saklanmaz, imzalıdır (HMAC-SHA256);
/// kullanıcıyı, kurumu ve verilme zamanını taşır, <see cref="Lifetime"/> geçerlidir. Yalnız özet tercihini kapatabilir.
/// </summary>
public interface IUnsubscribeTokens
{
    /// <summary>Bağlantının geçerlilik süresi.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    string Create(Guid organizationId, Guid userId, DateTimeOffset issuedAt);

    /// <summary>İmza geçerli ve süre dolmamışsa kurum ve kullanıcı; değilse (bozuk, değiştirilmiş, süresi dolmuş) <c>null</c>.</summary>
    UnsubscribeTokenClaims? Validate(string token, DateTimeOffset now);
}

public sealed record UnsubscribeTokenClaims(
    Guid OrganizationId,
    Guid UserId,
    DateTimeOffset IssuedAt
);
