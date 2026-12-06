using CompanyScorecard.Application.Features.Auth.Commands.Login;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(ISender sender) : ControllerBase
{
    /// <summary>E-posta ve parolayla giriş.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EndpointName("login")]
    [EndpointSummary("E-posta ve parolayla giriş")]
    [ProducesResponseType<LoginResponseBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    public async Task<ActionResult<LoginResponseBody>> Login(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new LoginCommand(request.Email, request.Password),
            cancellationToken
        );
        return Ok(
            new LoginResponseBody { AccessToken = result.AccessToken, ExpiresAt = result.ExpiresAt }
        );
    }
}
