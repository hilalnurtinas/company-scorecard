using System.Security.Claims;
using CompanyScorecard.Application.Common.Security;

namespace CompanyScorecard.WebAPI.Security;

/// <summary>
/// Kiracı bağlamı yalnız doğrulanmış JWT claim'lerinden okunur; sorgu, başlık ya da gövdedeki kurum
/// kimliği hiçbir zaman okunmaz (hassas alan 1).
/// </summary>
public sealed class HttpTenantContext(IHttpContextAccessor httpContextAccessor) : ITenantContext
{
    public Guid? OrganizationId => ReadGuid(SessionClaimTypes.OrganizationId);

    // JwtBearer gelen claim'leri eşler: "sub" → NameIdentifier (MapInboundClaims, bkz. JwtSetup).
    public Guid? UserId => ReadGuid(ClaimTypes.NameIdentifier);

    private Guid? ReadGuid(string claimType)
    {
        var user = httpContextAccessor.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        return Guid.TryParse(user.FindFirst(claimType)?.Value, out var value) && value != Guid.Empty
            ? value
            : null;
    }
}
