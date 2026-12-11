using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Security;
using NArchitecture.Core.Application.Rules;

namespace CompanyScorecard.Application.Features.Scorecard.Rules;

/// <summary>
/// Scorecard modülünün kuralları (spec 0016): yalnız oturum. Karne salt okunurdur; değiştiren bir kural
/// yoktur (mimari yasak 4).
/// </summary>
public sealed class ScorecardBusinessRules(ITenantContext tenantContext) : BaseBusinessRules
{
    /// <summary>Kurum ve kullanıcı yalnız oturumdan gelir (yasak 6); oturum yoksa 401.</summary>
    public (Guid OrganizationId, Guid UserId) EnsureSession()
    {
        if (
            tenantContext.OrganizationId is not { } organizationId
            || tenantContext.UserId is not { } userId
        )
        {
            throw new UnauthenticatedException();
        }

        return (organizationId, userId);
    }
}
