using CompanyScorecard.Domain.Users;

namespace CompanyScorecard.Domain.UnitTests.Users;

/// <summary>
/// NArchitecture <c>AuthorizationBehavior</c> "Admin" rolüne her isteği açar: böyle bir rol ADR'siz
/// eklenemez (docs/security.md, AuthN / AuthZ).
/// </summary>
public sealed class UserRoleNamesTests
{
    [Fact]
    public void RoleNames_NeverAdmin()
    {
        UserRoleNames.All.ShouldNotBeEmpty();
        UserRoleNames.All.ShouldAllBe(name =>
            !name.Contains("admin", StringComparison.OrdinalIgnoreCase)
        );
        Enum.GetValues<UserRole>()
            .Select(role => role.ToName())
            .ShouldAllBe(name => !name.Contains("admin", StringComparison.OrdinalIgnoreCase));
    }
}
