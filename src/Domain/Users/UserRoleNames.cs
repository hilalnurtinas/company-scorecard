namespace CompanyScorecard.Domain.Users;

/// <summary>Rollerin değişmeyen dış adları (token claim'i ve API).</summary>
public static class UserRoleNames
{
    public const string Owner = "owner";
    public const string Sales = "sales";
    public const string Finance = "finance";
    public const string Viewer = "viewer";

    public static readonly IReadOnlyList<string> All = [Owner, Sales, Finance, Viewer];

    public static string ToName(this UserRole role) =>
        role switch
        {
            UserRole.Owner => Owner,
            UserRole.Sales => Sales,
            UserRole.Finance => Finance,
            UserRole.Viewer => Viewer,
            _ => throw new ArgumentOutOfRangeException(nameof(role), role, null),
        };
}
