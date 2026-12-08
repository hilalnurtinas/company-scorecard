using System.Diagnostics.CodeAnalysis;
using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Quotes;
using NArchitecture.Core.Application.Rules;
using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Features.Quotes.Rules;

public sealed class QuoteBusinessRules(
    ITenantContext tenantContext,
    ICustomerRepository customers,
    IAssigneeLookup assignees
) : BaseBusinessRules
{
    /// <summary>Sorumlu alanının adı (istekteki <c>assigneeId</c>).</summary>
    public const string AssigneeField = "AssigneeId";

    public const string AssigneeRoleMessage =
        "Sorumlu, Sahip ya da Satış rolünde bir kullanıcı olmalı.";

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

    /// <summary>Teklif yok ya da başka kurumun: ikisi aynı yanıttır (varlık sızdırılmaz, Req 10).</summary>
    public T EnsureFound<T>([NotNull] T? entity)
        where T : class => entity ?? throw NotFound();

    /// <summary>
    /// Müşteri oturumdaki kurumun kartı olmalı; yoksa ya da başka kurumunsa "bulunamadı" (Req 10, plan
    /// R5) — alan hatası değil, her bulunamadı yanıtıyla aynı gövde.
    /// </summary>
    public async Task EnsureCustomerExistsAsync(
        Guid customerId,
        CancellationToken cancellationToken
    )
    {
        if (await customers.GetAsync(customerId, cancellationToken) is null)
        {
            throw NotFound();
        }
    }

    /// <summary>
    /// Sorumlu oturumdaki kurumun kullanıcısı olmalı (yoksa "bulunamadı"). Rol kuralı (Sahip ya da Satış)
    /// yalnız sorumlu atanırken ya da değiştirilirken uygulanır (Req 1): kayıtlı sorumlu korunarak teklif
    /// düzenlenebilir.
    /// </summary>
    public async Task EnsureAssigneeAsync(
        Guid assigneeId,
        bool isBeingAssigned,
        CancellationToken cancellationToken
    )
    {
        var assignee = await assignees.FindAsync(assigneeId, cancellationToken) ?? throw NotFound();
        if (isBeingAssigned && !assignee.IsEligible)
        {
            throw new ValidationException([
                new ValidationExceptionModel
                {
                    Property = AssigneeField,
                    Errors = [AssigneeRoleMessage],
                },
            ]);
        }
    }

    /// <summary>Kullanıcının açtığı sürüm güncel değilse kayıt reddedilir (Req 4).</summary>
    public void EnsureVersionIsCurrent(Quote quote, uint expectedVersion)
    {
        if (quote.Version != expectedVersion)
        {
            throw new QuoteConcurrencyConflictException();
        }
    }

    private static NotFoundException NotFound() => new("Kayıt bulunamadı.");
}
