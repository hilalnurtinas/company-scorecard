namespace CompanyScorecard.Application.Common.Security;

/// <summary>Erişim token'ındaki claim adları.</summary>
public static class SessionClaimTypes
{
    public const string UserId = "sub";
    public const string OrganizationId = "org_id";
    public const string Role = "role";
}
