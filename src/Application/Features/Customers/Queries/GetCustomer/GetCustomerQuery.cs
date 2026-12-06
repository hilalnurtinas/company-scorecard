using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Customers.Rules;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Customers.Queries.GetCustomer;

/// <summary>Müşteri kartı (dört rol). Başka kurumun kartı "bulunamadı"dır.</summary>
public sealed record GetCustomerQuery(Guid Id) : IRequest<CustomerResponse>, ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

public sealed class GetCustomerQueryHandler(
    CustomerBusinessRules rules,
    ICustomerRepository customers
) : IRequestHandler<GetCustomerQuery, CustomerResponse>
{
    public async Task<CustomerResponse> Handle(
        GetCustomerQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var customer = rules.EnsureFound(await customers.GetAsync(request.Id, cancellationToken));
        return CustomerResponse.From(customer);
    }
}
