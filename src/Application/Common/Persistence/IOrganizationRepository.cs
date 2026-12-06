using CompanyScorecard.Domain.Organizations;

namespace CompanyScorecard.Application.Common.Persistence;

/// <summary>Kiracı filtresine tabi okuma (yalnız oturumdaki kurum görünür).</summary>
public interface IOrganizationRepository
{
    Task<Organization?> GetAsync(Guid id, CancellationToken cancellationToken);
}
