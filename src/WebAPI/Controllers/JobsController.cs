using CompanyScorecard.Application.Features.Jobs.Commands.CancelJob;
using CompanyScorecard.Application.Features.Jobs.Commands.CompleteJob;
using CompanyScorecard.Application.Features.Jobs.Commands.CreateDirectJob;
using CompanyScorecard.Application.Features.Jobs.Commands.EndJob;
using CompanyScorecard.Application.Features.Jobs.Queries.GetDirectJobPreview;
using CompanyScorecard.Application.Features.Jobs.Queries.GetJob;
using CompanyScorecard.Application.Features.Jobs.Queries.GetJobEndPreview;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

/// <summary>
/// İş durum geçişleri (spec 0031): tamamla ve iptal et; süresiz işi sonlandırma ve önizlemesi (spec 0034); yalnız Sahip
/// ve Finans (komutların rol listesi). Kurum yalnız
/// oturumdan belirlenir; başka kurumun işi "bulunamadı" yanıtıyla aynıdır. İş, kazanılmış teklifin İş bölümünden
/// okunur (<c>GET /api/quotes/{id}/job</c>). Spec 0036: teklifsiz, doğrudan sözleşmeden iş açma ve önizlemesi (Sahip,
/// Satış, Finans); başka kurumun müşterisi "bulunamadı". Spec 0037: iş paneli — işin kendi okuma ucu (dört rol); yok ya
/// da başka kurumun iş aynı "bulunamadı" yanıtıdır.
/// </summary>
[ApiController]
[Authorize]
[Route("api/jobs")]
public sealed class JobsController(ISender sender) : ControllerBase
{
    [HttpPost]
    [EndpointName("createDirectJob")]
    [EndpointSummary(
        "Teklifsiz doğrudan sözleşme ile iş aç (Sahip, Satış, Finans; spec 0036): iş, gelir planı ve olay tek işlemde"
    )]
    [ProducesResponseType<CreatedDirectJobBody>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<ActionResult<CreatedDirectJobBody>> CreateDirect(
        [FromBody] CreateDirectJobRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CreateDirectJobCommand(
                request.CustomerId,
                request.Subject,
                request.Date,
                request.Amount,
                request.Template,
                request.Installments,
                request.StartPeriod,
                ManualAllocationLineBody.ToRequest(request.Lines)
            ),
            cancellationToken
        );

        // Konum ilk satırın panelidir (spec 0036 sözleşmesi; iş paneli ucu spec 0037'de eklendi, konum değişmez).
        return Created(
            $"/api/revenue-lines/{result.FirstLineId}",
            CreatedDirectJobBody.From(result)
        );
    }

    [HttpGet("{id:guid}")]
    [EndpointName("getJob")]
    [EndpointSummary(
        "İş paneli (dört rol; spec 0037): işin özeti, kaynağı (teklif ya da doğrudan sözleşme), gelir planı ve iş düzeyindeki olayları"
    )]
    [ProducesResponseType<JobDetailBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<ActionResult<JobDetailBody>> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetJobQuery(id), cancellationToken);
        return Ok(JobDetailBody.From(result));
    }

    [HttpPost("preview")]
    [EndpointName("previewDirectJob")]
    [EndpointSummary(
        "Teklifsiz iş gelir planı önizlemesi (Sahip, Satış, Finans; spec 0036 Req 5): hiçbir şey yazılmaz"
    )]
    [ProducesResponseType<AllocationPreviewBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    public async Task<ActionResult<AllocationPreviewBody>> PreviewDirect(
        [FromBody] DirectJobPreviewRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new GetDirectJobPreviewQuery(
                request.Date,
                request.Amount,
                request.Template,
                request.Installments,
                request.StartPeriod,
                ManualAllocationLineBody.ToRequest(request.Lines)
            ),
            cancellationToken
        );
        return Ok(AllocationPreviewBody.From(result));
    }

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

    [HttpGet("{id:guid}/end-preview")]
    [EndpointName("previewJobEnd")]
    [EndpointSummary(
        "Sonlandırma önizlemesi (Sahip, Finans; spec 0034 Req 3): hiçbir şey yazılmaz"
    )]
    [ProducesResponseType<JobEndPreviewBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<JobEndPreviewBody>> EndPreview(
        Guid id,
        // string?: boş son ay örtük [Required]'a takılmadan doğrulayıcıya ulaşır (Known traps).
        [FromQuery, BindRequired] string? endPeriod,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(new GetJobEndPreviewQuery(id, endPeriod), cancellationToken);
        return Ok(JobEndPreviewBody.From(result));
    }

    [HttpPost("{id:guid}/end")]
    [EndpointName("endJob")]
    [EndpointSummary(
        "Süresiz aylık tekrarlı işi sonlandır (Sahip, Finans; spec 0034): son aydan sonraki satırlar silinir, sözleşme düşer, iş ve olay tek işlemde"
    )]
    [ProducesResponseType<JobBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<JobBody>> End(
        Guid id,
        [FromBody] EndJobRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new EndJobCommand(id, request.EndPeriod, request.Version),
            cancellationToken
        );
        return Ok(JobBody.From(result));
    }
}
