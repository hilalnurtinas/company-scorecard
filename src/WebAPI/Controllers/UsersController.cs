using CompanyScorecard.Application.Features.Users;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

/// <summary>
/// Kullanıcı yönetimi (spec 0024; hassas alan 1, 3, 6). Yalnız Sahip. Kurum kimliği yalnız token'dan; başka kurumun
/// kullanıcısı ya da daveti 404. E-posta, ad ve davet bağlantısı loglanmaz.
/// </summary>
[ApiController]
[Authorize]
public sealed class UsersController(ISender sender) : ControllerBase
{
    [HttpGet("api/users")]
    [EndpointName("listUsers")]
    [EndpointSummary("Kurumun kullanıcıları ve açık davetleri (Sahip; spec 0024)")]
    [ProducesResponseType<UserListBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    public async Task<ActionResult<UserListBody>> List(CancellationToken cancellationToken) =>
        Ok(
            new UserListBody
            {
                Users =
                [
                    .. (await sender.Send(new ListUsersQuery(), cancellationToken)).Select(
                        UserListItemBody.From
                    ),
                ],
            }
        );

    [HttpPost("api/user-invitations")]
    [EndpointName("inviteUser")]
    [EndpointSummary("Kullanıcı davet et; bağlantı yalnız bu yanıtta (Sahip; spec 0024)")]
    [ProducesResponseType<InvitationLinkBody>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    public async Task<ActionResult<InvitationLinkBody>> Invite(
        [FromBody] InviteUserRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new InviteUserCommand(request.FullName, request.Email, RoleNames.To(request.Role)),
            cancellationToken
        );
        return Created("/api/users", InvitationLinkBody.From(result));
    }

    [HttpPost("api/user-invitations/{id:guid}/renew")]
    [EndpointName("renewInvitation")]
    [EndpointSummary("Davete yeni bağlantı; eskisi geçersizleşir (Sahip; spec 0024)")]
    [ProducesResponseType<InvitationLinkBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<InvitationLinkBody>> Renew(
        Guid id,
        [FromBody] VersionRequest request,
        CancellationToken cancellationToken
    ) =>
        Ok(
            InvitationLinkBody.From(
                await sender.Send(
                    new RenewInvitationCommand(id, request.Version),
                    cancellationToken
                )
            )
        );

    [HttpPost("api/user-invitations/{id:guid}/revoke")]
    [EndpointName("revokeInvitation")]
    [EndpointSummary("Daveti geri al (Sahip; spec 0024)")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<IActionResult> Revoke(
        Guid id,
        [FromBody] VersionRequest request,
        CancellationToken cancellationToken
    )
    {
        await sender.Send(new RevokeInvitationCommand(id, request.Version), cancellationToken);
        return NoContent();
    }

    [HttpPut("api/users/{id:guid}/role")]
    [EndpointName("changeUserRole")]
    [EndpointSummary(
        "Kullanıcının rolünü değiştir; o kişinin oturumu yenilenir (Sahip; spec 0024)"
    )]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<IActionResult> ChangeRole(
        Guid id,
        [FromBody] ChangeUserRoleRequest request,
        CancellationToken cancellationToken
    )
    {
        await sender.Send(
            new ChangeUserRoleCommand(id, RoleNames.To(request.Role), request.Version),
            cancellationToken
        );
        return NoContent();
    }

    [HttpPost("api/users/{id:guid}/deactivate")]
    [EndpointName("deactivateUser")]
    [EndpointSummary("Kullanıcının erişimini kapat (Sahip; spec 0024)")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<IActionResult> Deactivate(
        Guid id,
        [FromBody] VersionRequest request,
        CancellationToken cancellationToken
    )
    {
        await sender.Send(new DeactivateUserCommand(id, request.Version), cancellationToken);
        return NoContent();
    }

    [HttpPost("api/users/{id:guid}/reactivate")]
    [EndpointName("reactivateUser")]
    [EndpointSummary("Kullanıcının erişimini aç (Sahip; spec 0024)")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<IActionResult> Reactivate(
        Guid id,
        [FromBody] VersionRequest request,
        CancellationToken cancellationToken
    )
    {
        await sender.Send(new ReactivateUserCommand(id, request.Version), cancellationToken);
        return NoContent();
    }
}
