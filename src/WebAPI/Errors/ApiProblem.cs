namespace CompanyScorecard.WebAPI.Errors;

/// <summary>
/// RFC 9457 ProblemDetails (<c>contracts/openapi.json</c> → <c>ProblemDetails</c>): değişmeyen
/// İngilizce <see cref="Code"/> + Türkçe <see cref="Title"/>. Stack trace, SQL, iç tip adı yok.
/// </summary>
public sealed class ApiProblem
{
    public const string ContentType = "application/problem+json";

    public string? Type { get; init; }

    public required string Title { get; init; }

    public required int Status { get; init; }

    public string? Detail { get; init; }

    public string? Code { get; init; }

    public string? TraceId { get; init; }

    public IDictionary<string, string[]>? Errors { get; init; }

    /// <summary><c>customer.duplicate_title</c>: mevcut kartın kimliği ("Kartı aç").</summary>
    public Guid? ExistingCustomerId { get; init; }

    /// <summary><c>customer.duplicate_title</c>: mevcut kartın unvanı.</summary>
    public string? ExistingTitle { get; init; }
}
