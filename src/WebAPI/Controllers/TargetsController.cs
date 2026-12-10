using CompanyScorecard.Application.Features.Targets.Commands.RemoveTarget;
using CompanyScorecard.Application.Features.Targets.Commands.SetTarget;
using CompanyScorecard.Application.Features.Targets.Queries.GetTargetDetail;
using CompanyScorecard.Application.Features.Targets.Queries.GetTargetYear;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

/// <summary>
/// Aylık hedefler (spec 0015). Kurum yalnız oturumdan belirlenir. Okuma dört role açık; hedef koyma,
/// değiştirme ve kaldırma yalnız Sahip (komutların rol listesi). Gerçekleşme bu uçlarda yalnız okunur;
/// yazan bir uç yoktur (değişmez 1).
/// </summary>
[ApiController]
[Authorize]
[Route("api/targets")]
public sealed class TargetsController(ISender sender) : ControllerBase
{
    [HttpGet]
    [EndpointName("getTargetYear")]
    [EndpointSummary(
        "Yılın hedef tablosu (dört rol; spec 0015): 12 ay, 4 çeyrek, yıl; roll-up ve gerçekleşme sunucuda"
    )]
    [ProducesResponseType<TargetYearBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<ActionResult<TargetYearBody>> GetYear(
        [FromQuery] int? year,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(new GetTargetYearQuery(year), cancellationToken);
        return Ok(TargetYearBody.From(result));
    }

    [HttpGet("{year:int}/months/{month:int}")]
    [EndpointName("getMonthTarget")]
    [EndpointSummary("Ay (1–12) hedefinin ayrıntısı ve tarihçesi (dört rol; spec 0015)")]
    [ProducesResponseType<TargetDetailBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public Task<ActionResult<TargetDetailBody>> GetMonth(
        int year,
        int month,
        CancellationToken cancellationToken
    ) => GetAsync(year, TargetScope.Month, month, cancellationToken);

    [HttpPut("{year:int}/months/{month:int}")]
    [EndpointName("setMonthTarget")]
    [EndpointSummary(
        "Ay (1–12) hedefini koy ya da değiştir (yalnız Sahip; spec 0015): hedef, tarihçe ve olay tek işlemde; aynı değer değişiklik sayılmaz"
    )]
    [ProducesResponseType<TargetDetailBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public Task<ActionResult<TargetDetailBody>> SetMonth(
        int year,
        int month,
        [FromBody] SetTargetRequest request,
        CancellationToken cancellationToken
    ) => SetAsync(year, TargetScope.Month, month, request, cancellationToken);

    [HttpDelete("{year:int}/months/{month:int}")]
    [EndpointName("removeMonthTarget")]
    [EndpointSummary(
        "Ay (1–12) hedefini kaldır (yalnız Sahip; spec 0015): tarihçe ve olay tek işlemde"
    )]
    [ProducesResponseType<TargetDetailBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public Task<ActionResult<TargetDetailBody>> RemoveMonth(
        int year,
        int month,
        [FromQuery, BindRequired] uint version,
        CancellationToken cancellationToken
    ) => RemoveAsync(year, TargetScope.Month, month, version, cancellationToken);

    [HttpGet("{year:int}/quarters/{quarter:int}")]
    [EndpointName("getQuarterTarget")]
    [EndpointSummary("Çeyrek (1–4) hedefinin ayrıntısı ve tarihçesi (dört rol; spec 0015)")]
    [ProducesResponseType<TargetDetailBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public Task<ActionResult<TargetDetailBody>> GetQuarter(
        int year,
        int quarter,
        CancellationToken cancellationToken
    ) => GetAsync(year, TargetScope.Quarter, quarter, cancellationToken);

    [HttpPut("{year:int}/quarters/{quarter:int}")]
    [EndpointName("setQuarterTarget")]
    [EndpointSummary(
        "Çeyrek (1–4) hedefini koy ya da değiştir (yalnız Sahip; spec 0015): hedef, tarihçe ve olay tek işlemde; aynı değer değişiklik sayılmaz"
    )]
    [ProducesResponseType<TargetDetailBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public Task<ActionResult<TargetDetailBody>> SetQuarter(
        int year,
        int quarter,
        [FromBody] SetTargetRequest request,
        CancellationToken cancellationToken
    ) => SetAsync(year, TargetScope.Quarter, quarter, request, cancellationToken);

    [HttpDelete("{year:int}/quarters/{quarter:int}")]
    [EndpointName("removeQuarterTarget")]
    [EndpointSummary(
        "Çeyrek (1–4) hedefini kaldır (yalnız Sahip; spec 0015): tarihçe ve olay tek işlemde"
    )]
    [ProducesResponseType<TargetDetailBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public Task<ActionResult<TargetDetailBody>> RemoveQuarter(
        int year,
        int quarter,
        [FromQuery, BindRequired] uint version,
        CancellationToken cancellationToken
    ) => RemoveAsync(year, TargetScope.Quarter, quarter, version, cancellationToken);

    private async Task<ActionResult<TargetDetailBody>> GetAsync(
        int year,
        TargetScope scope,
        int index,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new GetTargetDetailQuery(year, scope, index),
            cancellationToken
        );
        return Ok(TargetDetailBody.From(result));
    }

    private async Task<ActionResult<TargetDetailBody>> SetAsync(
        int year,
        TargetScope scope,
        int index,
        SetTargetRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new SetTargetCommand(year, scope, index, request.Amount, request.Version),
            cancellationToken
        );
        return Ok(TargetDetailBody.From(result));
    }

    private async Task<ActionResult<TargetDetailBody>> RemoveAsync(
        int year,
        TargetScope scope,
        int index,
        uint version,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new RemoveTargetCommand(year, scope, index, version),
            cancellationToken
        );
        return Ok(TargetDetailBody.From(result));
    }
}
