namespace CompanyScorecard.WebAPI.Contracts;

/// <summary><c>contracts/openapi.json</c> → <c>InvitationTokenRequest</c>: bağlantı gövdede (yol ve sorgu loglanır).</summary>
public sealed class InvitationTokenRequest
{
    public string? Token { get; init; }
}

/// <summary><c>contracts/openapi.json</c> → <c>InvitationInfo</c> (spec 0024 Req 4).</summary>
public sealed class InvitationInfoBody
{
    public required string OrganizationName { get; init; }

    public required string FullName { get; init; }

    public required string Email { get; init; }
}

/// <summary><c>contracts/openapi.json</c> → <c>AcceptInvitationRequest</c>.</summary>
public sealed class AcceptInvitationRequest
{
    public string? Token { get; init; }

    public string? Password { get; init; }

    public string? PasswordConfirmation { get; init; }
}
