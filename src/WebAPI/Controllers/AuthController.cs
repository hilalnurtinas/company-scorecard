using CompanyScorecard.Application.Features.Auth.Commands;
using CompanyScorecard.Application.Features.Auth.Commands.Login;
using CompanyScorecard.Application.Features.Auth.Commands.Logout;
using CompanyScorecard.Application.Features.Auth.Commands.Refresh;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using CompanyScorecard.WebAPI.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

/// <summary>
/// Oturum uçları (spec 0004, 0039). Erişim token'ı gövdede; yenileme token'ı yalnız <see cref="RefreshCookie"/>'de.
/// Yenileme ve çıkış yalnız POST, yalnız uygulamanın kökünden (<see cref="AllowedOriginAttribute"/>); üç uç da IP
/// başına hız sınırlıdır (<see cref="AuthRateLimits"/>).
/// </summary>
[ApiController]
[Route("api/auth")]
public sealed class AuthController(ISender sender, TimeProvider timeProvider) : ControllerBase
{
    /// <summary>E-posta ve parolayla giriş.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(AuthRateLimits.Login)]
    [EndpointName("login")]
    [EndpointSummary("E-posta ve parolayla giriş")]
    [ProducesResponseType<LoginResponseBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status429TooManyRequests, ApiProblem.ContentType)]
    public async Task<ActionResult<LoginResponseBody>> Login(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new LoginCommand(request.Email, request.Password),
            cancellationToken
        );
        return Issue(result);
    }

    /// <summary>Cookie'deki yenileme token'ıyla yeni erişim token'ı; gövde yok.</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [AllowedOrigin]
    [EnableRateLimiting(AuthRateLimits.Refresh)]
    [EndpointName("refreshSession")]
    [EndpointSummary("Oturumsuz: cookie'deki yenileme token'ıyla yeni erişim token'ı")]
    [ProducesResponseType<LoginResponseBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status429TooManyRequests, ApiProblem.ContentType)]
    public async Task<ActionResult<LoginResponseBody>> Refresh(CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new RefreshSessionCommand(RefreshCookie.Read(Request)),
            cancellationToken
        );
        return Issue(result);
    }

    /// <summary>Cookie'deki zinciri iptal eder ve cookie'yi siler; cookie yoksa da 204.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [AllowedOrigin]
    [EnableRateLimiting(AuthRateLimits.Logout)]
    [EndpointName("logout")]
    [EndpointSummary("Oturumsuz: cookie'deki zinciri iptal eder ve cookie'yi siler")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status429TooManyRequests, ApiProblem.ContentType)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        await sender.Send(new LogoutCommand(RefreshCookie.Read(Request)), cancellationToken);
        RefreshCookie.Delete(Response);
        return NoContent();
    }

    /// <summary>Yeni yenileme token'ı varsa cookie'ye yazılır (toleransta cookie değişmez); gövdede yalnız erişim token'ı.</summary>
    private OkObjectResult Issue(SessionTokens result)
    {
        if (result.RefreshToken is { } refresh)
        {
            RefreshCookie.Append(Response, refresh, timeProvider.GetUtcNow());
        }

        return Ok(
            new LoginResponseBody { AccessToken = result.AccessToken, ExpiresAt = result.ExpiresAt }
        );
    }
}
