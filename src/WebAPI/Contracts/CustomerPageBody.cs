namespace CompanyScorecard.WebAPI.Contracts;

/// <summary><c>contracts/openapi.json</c> → <c>CustomerPage</c>.</summary>
public sealed class CustomerPageBody
{
    public required IReadOnlyList<CustomerBody> Items { get; init; }

    public required int Total { get; init; }

    public required int Page { get; init; }

    public required int PageSize { get; init; }
}
