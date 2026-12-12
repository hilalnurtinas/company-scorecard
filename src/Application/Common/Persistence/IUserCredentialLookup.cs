using CompanyScorecard.Domain.Users;

namespace CompanyScorecard.Application.Common.Persistence;

/// <summary>
/// Giriş için kurumlar arası kullanıcı araması — kiracı filtresinin tek istisnası (ADR-0006).
/// Yalnız parola doğrulaması için gereken alanları döndürür.
/// </summary>
public interface IUserCredentialLookup
{
    Task<UserCredential?> FindByEmailAsync(string email, CancellationToken cancellationToken);
}

public sealed record UserCredential(
    Guid UserId,
    Guid OrganizationId,
    string PasswordHash,
    UserRole Role,
    string FullName,
    bool IsActive = true,
    int SessionVersion = 1
);

/// <summary>
/// Oturum denetimi (spec 0024 Req 8): oturumdaki kullanıcının güncel sürümü ve etkinliği. Kiracı filtresi altında
/// (kurum token'dan); kullanıcı başka kurumdaysa ya da yoksa <c>null</c>.
/// </summary>
public interface IUserSessionLookup
{
    Task<UserSessionState?> FindAsync(Guid userId, CancellationToken cancellationToken);
}

public sealed record UserSessionState(int SessionVersion, bool IsActive);
