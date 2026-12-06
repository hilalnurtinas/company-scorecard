using CompanyScorecard.Application.Features.Organizations.Queries.GetCurrentOrganization;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

[ApiController]
[Authorize]
[Route("api/organizations")]
public sealed class OrganizationsController(ISender sender) : ControllerBase
{
    /// <summary>
    /// Oturumdaki kullanıcının kurumu. Kurum yalnız oturumdan belirlenir: istekteki her türlü kurum
    /// kimliği (sorgu, başlık, gövde) yok sayılır — uç hiçbirini bağlamaz.
    /// </summary>
    [HttpGet("current")]
    [EndpointName("getCurrentOrganization")]
    [EndpointSummary("Oturumdaki kullanıcının kurumu ve kendisi")]
    [ProducesResponseType<CurrentOrganizationResponseBody>(
        StatusCodes.Status200OK,
        "application/json"
    )]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    public async Task<ActionResult<CurrentOrganizationResponseBody>> GetCurrent(
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(new GetCurrentOrganizationQuery(), cancellationToken);
        return Ok(
            new CurrentOrganizationResponseBody
            {
                OrganizationName = result.OrganizationName,
                UserName = result.UserName,
                Role = result.Role switch
                {
                    UserRoleNames.Owner => RoleName.Owner,
                    UserRoleNames.Sales => RoleName.Sales,
                    UserRoleNames.Finance => RoleName.Finance,
                    UserRoleNames.Viewer => RoleName.Viewer,
                    _ => throw new InvalidOperationException("Bilinmeyen rol."),
                },
            }
        );
    }
}
