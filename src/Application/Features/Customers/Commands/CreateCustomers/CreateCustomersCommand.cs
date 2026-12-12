using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Customers.Rules;
using CompanyScorecard.Domain.Customers;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Customers.Commands.CreateCustomers;

/// <summary>
/// Toplu müşteri oluşturma (spec 0021 Req 9; Sahip, Satış). Yalnız Excel aktarımının zinciri içinden gönderilir:
/// alanlar ve unvan benzersizliği aktarımda doğrulanmıştır (0005 kuralları); kartlar tek kayıtta yazılır,
/// unvan dizini çakışırsa hiçbiri yazılmaz. Müşteriler modülünün tablosuna yalnız bu modül yazar.
/// </summary>
public sealed record CreateCustomersCommand(IReadOnlyList<ICustomerFields> Customers)
    : IRequest<int>,
        ISecuredRequest
{
    public string[] Roles => [UserRoleNames.Owner, UserRoleNames.Sales];
}

public sealed class CreateCustomersCommandHandler(
    CustomerBusinessRules rules,
    ICustomerRepository customers,
    TimeProvider timeProvider
) : IRequestHandler<CreateCustomersCommand, int>
{
    public async Task<int> Handle(
        CreateCustomersCommand request,
        CancellationToken cancellationToken
    )
    {
        var organizationId = rules.EnsureSession();
        var now = timeProvider.GetUtcNow();
        var created = request
            .Customers.Select(c =>
                Customer.Create(
                    organizationId,
                    c.Title,
                    c.ContactName,
                    c.Email,
                    c.Phone,
                    c.Tags,
                    now
                )
            )
            .ToList();
        await customers.AddRangeAsync(created, cancellationToken);
        return created.Count;
    }
}
