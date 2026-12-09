using CompanyScorecard.Application.Features.Customers;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary><c>contracts/openapi.json</c> → <c>Customer</c>.</summary>
public sealed class CustomerBody
{
    public required Guid Id { get; init; }

    public required string Title { get; init; }

    public string? ContactName { get; init; }

    public string? Email { get; init; }

    public string? Phone { get; init; }

    public required IReadOnlyList<string> Tags { get; init; }

    /// <summary>İyimser kilit sürümü; düzenlemede geri gönderilir.</summary>
    public required uint Version { get; init; }

    public static CustomerBody From(CustomerResponse customer) =>
        new()
        {
            Id = customer.Id,
            Title = customer.Title,
            ContactName = customer.ContactName,
            Email = customer.Email,
            Phone = customer.Phone,
            Tags = customer.Tags,
            Version = customer.Version,
        };
}
