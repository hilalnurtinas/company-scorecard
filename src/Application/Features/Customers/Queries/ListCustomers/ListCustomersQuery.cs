using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Customers.Rules;
using CompanyScorecard.Domain.Customers;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Customers.Queries.ListCustomers;

/// <summary>
/// Kurumun müşterileri (dört rol): unvana göre Türkçe alfabe sırası, 50'lik sayfa; arama unvan,
/// yetkili ve etiketlerde büyük/küçük harfe ve Türkçe karaktere duyarsız (Req 8, 9).
/// </summary>
public sealed record ListCustomersQuery(string? Search, int Page)
    : IRequest<CustomerPageResponse>,
        ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

public sealed record CustomerPageResponse(
    IReadOnlyList<CustomerResponse> Items,
    int Total,
    int Page,
    int PageSize
);

public sealed class ListCustomersQueryHandler(
    CustomerBusinessRules rules,
    ICustomerRepository customers
) : IRequestHandler<ListCustomersQuery, CustomerPageResponse>
{
    public async Task<CustomerPageResponse> Handle(
        ListCustomersQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var search = CustomerText.Fold(request.Search);
        var result = await customers.ListAsync(
            search.Length == 0 ? null : search,
            request.Page,
            cancellationToken
        );
        return new CustomerPageResponse(
            [.. result.Items.Select(CustomerResponse.From)],
            result.Total,
            request.Page,
            ICustomerRepository.PageSize
        );
    }
}
