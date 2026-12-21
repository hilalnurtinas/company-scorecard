using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Users;

namespace CompanyScorecard.Application.Common.Persistence;

/// <summary>
/// Kullanıcılar ve davetler (spec 0024). Kiracı filtresi altında; kullanıcı tablosuna yalnız Organizations /
/// Identity modülü yazar.
/// </summary>
public interface IUserRepository
{
    /// <summary>Kiracı filtresine tabi okuma (izlenmez; oturumdaki kurumun kullanıcısı).</summary>
    Task<User?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<User>> ListUsersAsync(CancellationToken cancellationToken);

    /// <summary>Kabul ya da geri alınmamış davetler (süresi dolanlar dahil).</summary>
    Task<IReadOnlyList<UserInvitation>> ListOpenInvitationsAsync(
        CancellationToken cancellationToken
    );

    Task<User?> FindUserAsync(Guid id, CancellationToken cancellationToken);

    Task<UserInvitation?> FindInvitationAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Oturumun kurumu (izlenir: sahip sürümü için).</summary>
    Task<Organization> GetOrganizationAsync(CancellationToken cancellationToken);

    Task<int> CountActiveOwnersAsync(CancellationToken cancellationToken);

    void Add(UserInvitation invitation);

    /// <summary>
    /// Spec 0039 Req 6: kullanıcının bütün açık oturum zincirlerini iptal eder. Açık transaction'a katılır (rol
    /// değişikliği ve erişim kapatma ile aynı işlem: <see cref="IChainTransaction"/>).
    /// </summary>
    Task RevokeRefreshSessionsAsync(
        Guid userId,
        DateTimeOffset now,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Kaydeder. <paramref name="expectedVersions"/>: isteğin taşıdığı sürüm (iyimser kilit); eşzamanlı değişiklik
    /// <c>UserConflictException.Concurrency</c>.
    /// </summary>
    Task SaveAsync(
        CancellationToken cancellationToken,
        params (object Entity, uint Version)[] expectedVersions
    );
}
