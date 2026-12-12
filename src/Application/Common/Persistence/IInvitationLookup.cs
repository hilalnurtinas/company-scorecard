using CompanyScorecard.Domain.Users;

namespace CompanyScorecard.Application.Common.Persistence;

/// <summary>Davet sayfası ve kabul için gereken en az alan (ADR-0008).</summary>
public sealed record InvitationCredential(
    Guid Id,
    Guid OrganizationId,
    string OrganizationName,
    string FullName,
    string Email,
    UserRole Role,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? AcceptedAt,
    DateTimeOffset? RevokedAt
)
{
    public bool IsPendingAt(DateTimeOffset now) =>
        AcceptedAt is null && RevokedAt is null && now < ExpiresAt;
}

/// <summary>
/// ADR-0008: kiracı filtresinin ikinci ve dar istisnası. Davet bağlantısının özetiyle davet ve e-postanın bekleyen
/// bir davete ait olup olmadığı kurumlar arası aranır.
/// </summary>
public interface IInvitationLookup
{
    Task<InvitationCredential?> FindByTokenHashAsync(
        string tokenHash,
        CancellationToken cancellationToken
    );

    Task<bool> IsEmailPendingAsync(
        string email,
        DateTimeOffset now,
        CancellationToken cancellationToken
    );
}
