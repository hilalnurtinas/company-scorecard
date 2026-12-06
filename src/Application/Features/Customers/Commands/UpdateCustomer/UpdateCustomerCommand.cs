using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Customers.Rules;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Customers.Commands.UpdateCustomer;

/// <summary>
/// Kartın tüm alanlarını düzenler (Sahip, Satış). <see cref="Version"/> kartın açıldığı andaki
/// sürümüdür; arada başkası kaydetmişse reddedilir. Kurum kimliği taşımaz (yasak 6).
/// </summary>
public sealed record UpdateCustomerCommand(
    Guid Id,
    string Title,
    string? ContactName,
    string? Email,
    string? Phone,
    IReadOnlyList<string?>? Tags,
    uint Version
) : IRequest<CustomerResponse>, ISecuredRequest, ICustomerFields
{
    public string[] Roles => [UserRoleNames.Owner, UserRoleNames.Sales];
}

public sealed class UpdateCustomerCommandHandler(
    CustomerBusinessRules rules,
    ICustomerRepository customers,
    TimeProvider timeProvider
) : IRequestHandler<UpdateCustomerCommand, CustomerResponse>
{
    public async Task<CustomerResponse> Handle(
        UpdateCustomerCommand request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var customer = rules.EnsureFound(
            await customers.GetForUpdateAsync(request.Id, cancellationToken)
        );
        rules.EnsureVersionIsCurrent(customer, request.Version);
        await rules.EnsureTitleIsAvailableAsync(request.Title, customer.Id, cancellationToken);
        customer.Update(
            request.Title,
            request.ContactName,
            request.Email,
            request.Phone,
            request.Tags,
            timeProvider.GetUtcNow()
        );
        await customers.UpdateAsync(customer, request.Version, cancellationToken);
        return CustomerResponse.From(customer);
    }
}
