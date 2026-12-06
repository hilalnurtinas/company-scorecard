using CompanyScorecard.Domain.Users;

namespace CompanyScorecard.Application.Common.Persistence;

/// <summary>Kiracı filtresine tabi okuma (yalnız oturumdaki kurumun kullanıcıları görünür).</summary>
public interface IUserRepository
{
    Task<User?> GetAsync(Guid id, CancellationToken cancellationToken);
}
