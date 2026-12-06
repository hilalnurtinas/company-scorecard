using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Customers.Rules;
using CompanyScorecard.Domain.Customers;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Customers.Commands.CreateCustomer;

/// <summary>Yeni müşteri kartı (Sahip, Satış). Kurum kimliği taşımaz (yasak 6).</summary>
public sealed record CreateCustomerCommand(
    string Title,
    string? ContactName,
    string? Email,
    string? Phone,
    IReadOnlyList<string?>? Tags
) : IRequest<CustomerResponse>, ISecuredRequest, ICustomerFields
{
    public string[] Roles => [UserRoleNames.Owner, UserRoleNames.Sales];
}

public sealed class CreateCustomerCommandHandler(
    CustomerBusinessRules rules,
    ICustomerRepository customers,
    TimeProvider timeProvider
) : IRequestHandler<CreateCustomerCommand, CustomerResponse>
{
    public async Task<CustomerResponse> Handle(
        CreateCustomerCommand request,
        CancellationToken cancellationToken
    )
    {
        var organizationId = rules.EnsureSession();
        await rules.EnsureTitleIsAvailableAsync(request.Title, null, cancellationToken);
        var customer = Customer.Create(
            organizationId,
            request.Title,
            request.ContactName,
            request.Email,
            request.Phone,
            request.Tags,
            timeProvider.GetUtcNow()
        );
        await customers.AddAsync(customer, cancellationToken);
        return CustomerResponse.From(customer);
    }
}
