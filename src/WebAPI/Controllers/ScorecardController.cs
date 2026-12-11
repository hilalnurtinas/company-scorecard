using CompanyScorecard.Application.Features.Scorecard.Queries.GetScorecard;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

/// <summary>
/// Karne (spec 0016): dört role açık, salt okunur; yazan bir uç yoktur (değişmez 1, 4; yasak 4). Kurum
/// yalnız oturumdan belirlenir.
/// </summary>
[ApiController]
[Authorize]
[Route("api/scorecard")]
public sealed class ScorecardController(ISender sender) : ControllerBase
{
    [HttpGet]
    [EndpointName("getScorecard")]
    [EndpointSummary(
        "Karne (dört rol, salt okunur; spec 0016): dört kahraman kart, son 6 ay, ileri 3 ay; tüm hesap sunucuda"
    )]
    [ProducesResponseType<ScorecardBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    public async Task<ActionResult<ScorecardBody>> Get(CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetScorecardQuery(), cancellationToken);
        return Ok(ScorecardBody.From(result));
    }
}
