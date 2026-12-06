using System.ComponentModel.DataAnnotations;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary><c>contracts/openapi.json</c> → <c>LoginRequest</c>.</summary>
public sealed class LoginRequest
{
    [EmailAddress]
    public required string Email { get; init; }

    public required string Password { get; init; }
}
