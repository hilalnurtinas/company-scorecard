using System.ComponentModel.DataAnnotations;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>UpdateQuoteRequest</c>. <see cref="Version"/> teklifin açıldığı
/// andaki sürümüdür; tutar tr-TR dizesidir.
/// </summary>
public sealed class UpdateQuoteRequest
{
    public required Guid CustomerId { get; init; }

    [Required(AllowEmptyStrings = true)]
    public required string Subject { get; init; }

    [Required(AllowEmptyStrings = true)]
    public required string Amount { get; init; }

    public required DateOnly QuoteDate { get; init; }

    public DateOnly? ValidUntil { get; init; }

    public required Guid AssigneeId { get; init; }

    public string? Note { get; init; }

    public required uint Version { get; init; }
}
