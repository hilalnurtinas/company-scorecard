using System.ComponentModel.DataAnnotations;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>UpdateCustomerRequest</c>. <see cref="Version"/> kartın
/// açıldığı andaki sürümüdür.
/// </summary>
public sealed class UpdateCustomerRequest
{
    [Required(AllowEmptyStrings = true)]
    public required string Title { get; init; }

    public string? ContactName { get; init; }

    public string? Email { get; init; }

    public string? Phone { get; init; }

    public IReadOnlyList<string>? Tags { get; init; }

    public required uint Version { get; init; }
}
