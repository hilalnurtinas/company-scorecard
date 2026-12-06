using System.Diagnostics.CodeAnalysis;
using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Security;
using NArchitecture.Core.Application.Rules;
using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Features.Organizations.Rules;

public sealed class OrganizationBusinessRules(ITenantContext tenantContext) : BaseBusinessRules
{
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

    public T EnsureFound<T>([NotNull] T? entity)
        where T : class => entity ?? throw new NotFoundException("Kayıt bulunamadı.");
}
