using CompanyScorecard.Application.Features.Invitations;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

/// <summary>
/// Davet kabulü (spec 0024 Req 4; anonim; ADR-0008). Bağlantı yalnız istek gövdesinde gelir: yol ve sorgu dizesi istek
/// loglarına düşer. Parola ve bağlantı loglanmaz.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/invitations")]
public sealed class InvitationsController(ISender sender) : ControllerBase
{
    [HttpPost("lookup")]
    [EndpointName("getInvitation")]
    [EndpointSummary("Davet bağlantısının kurumu, adı ve e-postası (anonim; spec 0024)")]
    [ProducesResponseType<InvitationInfoBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    public async Task<ActionResult<InvitationInfoBody>> Lookup(
        [FromBody] InvitationTokenRequest request,
        CancellationToken cancellationToken
    )
    {
        var info = await sender.Send(new GetInvitationQuery(request.Token), cancellationToken);
        return Ok(
            new InvitationInfoBody
            {
                OrganizationName = info.OrganizationName,
                FullName = info.FullName,
                Email = info.Email,
            }
        );
    }

    [HttpPost("accept")]
    [EndpointName("acceptInvitation")]
    [EndpointSummary(
        "Daveti kabul et: parolayı belirle, giriş yapmış olarak dön (anonim; spec 0024)"
    )]
    [ProducesResponseType<LoginResponseBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    public async Task<ActionResult<LoginResponseBody>> Accept(
        [FromBody] AcceptInvitationRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new AcceptInvitationCommand(
                request.Token,
                request.Password,
                request.PasswordConfirmation
            ),
            cancellationToken
        );
        return Ok(
            new LoginResponseBody { AccessToken = result.AccessToken, ExpiresAt = result.ExpiresAt }
        );
    }
}
