using System.Globalization;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace CompanyScorecard.WebAPI.Security;

/// <summary>
/// Spec 0024 Req 8: her kimliği doğrulanmış istekte token'ın oturum sürümü (<c>sv</c>) kullanıcının güncel sürümüyle
/// karşılaştırılır. Rol değişince ya da erişim kapanınca sürüm artar; eski token 401 <c>auth.session_expired</c> alır.
/// Birincil anahtarla tek satır; kiracı filtresi doğrulanmış kimlikten (yasak 6).
/// </summary>
public static class SessionVersionCheck
{
    public const string ExpiredItem = "scorecard.session_expired";

    public static async Task ValidateAsync(TokenValidatedContext context)
    {
        var principal = context.Principal;
        var userId = principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        var version = principal?.FindFirst(SessionClaimTypes.SessionVersion)?.Value;
        var organizationId = principal?.FindFirst(SessionClaimTypes.OrganizationId)?.Value;
        if (
            principal is null
            || !Guid.TryParse(userId, out var id)
            || !Guid.TryParse(organizationId, out _)
            || !int.TryParse(version, NumberStyles.None, CultureInfo.InvariantCulture, out var sv)
        )
        {
            // Eksik ya da bozuk oturum claim'i: oturum sona ermedi, kimlik geçersiz (genel 401).
            context.Fail("Oturum claim'leri eksik.");
            return;
        }

        // Kiracı bağlamı HttpContext.User'dan okur; doğrulanmış kimlik bu noktada henüz atanmadı.
        context.HttpContext.User = principal;
        var lookup = context.HttpContext.RequestServices.GetRequiredService<IUserSessionLookup>();
        var state = await lookup.FindAsync(id, context.HttpContext.RequestAborted);
        if (state is null || !state.IsActive || state.SessionVersion != sv)
        {
            Expire(context);
        }
    }

    private static void Expire(TokenValidatedContext context)
    {
        // Kiracı sorgusu için atanan kimlik geri alınır: reddedilen token'ın kimliği istekte kalmamalı.
        context.HttpContext.User = new System.Security.Claims.ClaimsPrincipal(
            new System.Security.Claims.ClaimsIdentity()
        );
        context.HttpContext.Items[ExpiredItem] = true;
        context.Fail("Oturum sürümü geçersiz.");
    }
}
