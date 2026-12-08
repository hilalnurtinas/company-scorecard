using System.Diagnostics.CodeAnalysis;
using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Customers;
using NArchitecture.Core.Application.Rules;
using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Features.Customers.Rules;

public sealed class CustomerBusinessRules(
    ITenantContext tenantContext,
    ICustomerRepository customers
) : BaseBusinessRules
{
    /// <summary>Kurum yalnız oturumdan gelir (yasak 6); oturum yoksa 401.</summary>
    public Guid EnsureSession()
    {
        if (tenantContext.OrganizationId is not { } organizationId || tenantContext.UserId is null)
        {
            throw new UnauthenticatedException();
        }

        return organizationId;
    }

    /// <summary>Kart yok ya da başka kurumun: ikisi aynı yanıttır (varlık sızdırılmaz, Req 10).</summary>
    public Customer EnsureFound([NotNull] Customer? customer) =>
        customer ?? throw new NotFoundException("Kayıt bulunamadı.");

    /// <summary>
    /// Unvan kurum içinde benzersiz (Req 3). Kartın kendi unvanı çakışma sayılmaz (Req 4). Eşzamanlı
    /// yarışta son sözü veritabanı indeksi söyler (repository aynı istisnayı üretir).
    /// </summary>
    public async Task EnsureTitleIsAvailableAsync(
        string title,
        Guid? ownCustomerId,
        CancellationToken cancellationToken
    )
    {
        var match = await customers.FindByTitleKeyAsync(
            CustomerText.TitleKey(title),
            cancellationToken
        );
        if (match is not null && match.Id != ownCustomerId)
        {
            throw new DuplicateCustomerTitleException(match.Id, match.Title);
        }
    }

    /// <summary>Kullanıcının açtığı sürüm güncel değilse kayıt reddedilir (Req 5).</summary>
    public void EnsureVersionIsCurrent(Customer customer, uint expectedVersion)
    {
        if (customer.Version != expectedVersion)
        {
            throw new CustomerConcurrencyConflictException();
        }
    }
}
