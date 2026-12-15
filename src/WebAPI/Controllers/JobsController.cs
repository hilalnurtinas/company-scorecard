using CompanyScorecard.Application.Features.Jobs.Commands.CancelJob;
using CompanyScorecard.Application.Features.Jobs.Commands.CompleteJob;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

/// <summary>
/// İş durum geçişleri (spec 0031): tamamla ve iptal et, yalnız Sahip ve Finans (komutların rol listesi). Kurum yalnız
/// oturumdan belirlenir; başka kurumun işi "bulunamadı" yanıtıyla aynıdır. İş, kazanılmış teklifin İş bölümünden
/// okunur (<c>GET /api/quotes/{id}/job</c>).
/// </summary>
[ApiController]
[Authorize]
[Route("api/jobs")]
public sealed class JobsController(ISender sender) : ControllerBase
{
    [HttpPost("{id:guid}/complete")]
    [EndpointName("completeJob")]
    [EndpointSummary(
        "İşi tamamla (Sahip, Finans; spec 0031): tüm satırlar tahsil edilmişse; iş ve olay tek işlemde"
    )]
    [ProducesResponseType<JobBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<JobBody>> Complete(
        Guid id,
        [FromBody] CompleteJobRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CompleteJobCommand(id, request.Version),
            cancellationToken
        );
        return Ok(JobBody.From(result));
    }

    [HttpPost("{id:guid}/cancel")]
    [EndpointName("cancelJob")]
    [EndpointSummary("İşi iptal et (Sahip, Finans; spec 0031): gerekçeli; iş ve olay tek işlemde")]
    [ProducesResponseType<JobBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<JobBody>> Cancel(
        Guid id,
        [FromBody] CancelJobRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CancelJobCommand(id, request.Reason, request.Version),
            cancellationToken
        );
        return Ok(JobBody.From(result));
    }
}
