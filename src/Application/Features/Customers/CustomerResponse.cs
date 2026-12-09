using CompanyScorecard.Domain.Customers;

namespace CompanyScorecard.Application.Features.Customers;

/// <summary>Müşteri kartı; <see cref="Version"/> düzenlemede geri gönderilir (iyimser kilit).</summary>
public sealed record CustomerResponse(
    Guid Id,
    string Title,
    string? ContactName,
    string? Email,
    string? Phone,
    IReadOnlyList<string> Tags,
    uint Version
)
{
    public static CustomerResponse From(Customer customer) =>
        new(
            customer.Id,
            customer.Title,
            customer.ContactName,
            customer.Email,
            customer.Phone,
            customer.Tags,
            customer.Version
        );
}
