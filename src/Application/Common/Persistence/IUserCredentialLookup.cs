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
    string FullName
);
