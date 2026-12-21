using CompanyScorecard.Application.Features.Auth.Commands;

namespace CompanyScorecard.WebAPI.Security;

/// <summary>
/// Yenileme token'ı cookie'si (spec 0039 Req 1, ADR-0014): <c>HttpOnly; Secure; SameSite=Strict; Path=/api/auth</c>.
/// Yalnız oturum uçlarına gider; diğer uçlar cookie'ye bakmaz (yalnız <c>Authorization</c> başlığı). Değer loglanmaz.
/// </summary>
public static class RefreshCookie
{
    public const string Name = "scorecard_refresh";
    public const string Path = "/api/auth";

    public static string? Read(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Cookies.TryGetValue(Name, out var value) ? value : null;
    }

    /// <summary>Yeni token: ömür, zincirin güncel token'ının geçerli kaldığı süre (hareketsizlik ve mutlak sınır).</summary>
    public static void Append(HttpResponse response, IssuedRefreshToken token, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(token);
        var options = Options();
        var maxAge = token.ExpiresAt - now;
        options.MaxAge = maxAge > TimeSpan.Zero ? maxAge : TimeSpan.Zero;
        response.Cookies.Append(Name, token.Value, options);
    }

    public static void Delete(HttpResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Cookies.Delete(Name, Options());
    }

    private static CookieOptions Options() =>
        new()
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = Path,
            IsEssential = true,
        };
}
