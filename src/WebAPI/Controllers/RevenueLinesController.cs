using CompanyScorecard.Application.Features.Collections.Commands.CollectRevenueLine;
using CompanyScorecard.Application.Features.Collections.Commands.ReverseCollection;
using CompanyScorecard.Application.Features.Collections.Queries.GetCollectionSummary;
using CompanyScorecard.Application.Features.Collections.Queries.GetCollectPreview;
using CompanyScorecard.Application.Features.Collections.Queries.GetRevenueLine;
using CompanyScorecard.Application.Features.Collections.Queries.ListRevenueLines;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

/// <summary>
/// Gelir planı satırları ve tahsilat (spec 0012). Kurum yalnız oturumdan belirlenir; başka kurumun satırı
/// "bulunamadı" yanıtıyla aynıdır. Okuma dört role açık; tahsilat, önizlemesi ve tahsilatı geri alma (spec
/// 0013) yalnız Sahip ve Finans (komutların rol listesi). Gerçekleşmeyi doğrudan yazan bir uç yoktur (BR-9):
/// gerçekleşme yalnız tahsilattan oluşur, geri alma onu tahsilat tarihinin ayından düşürür.
/// </summary>
[ApiController]
[Authorize]
[Route("api/revenue-lines")]
public sealed class RevenueLinesController(ISender sender) : ControllerBase
{
    [HttpGet]
    [EndpointName("listRevenueLines")]
    [EndpointSummary(
        "Kurumun gelir planı satırları (dört rol; spec 0012): dönem → iş no → oluşma sırası, 50'lik sayfa, iş no ve müşteride Türkçe karaktere duyarsız arama"
    )]
    [EndpointDescription("status: open (varsayılan) · overdue · collected · all")]
    [ProducesResponseType<RevenueLinePageBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    public async Task<ActionResult<RevenueLinePageBody>> List(
        [FromQuery] string? search,
        [FromQuery] string? status,
        CancellationToken cancellationToken,
        [FromQuery] int page = 1
    )
    {
        var result = await sender.Send(
            new ListRevenueLinesQuery(search, status, page),
            cancellationToken
        );
        return Ok(RevenueLinePageBody.From(result));
    }

    [HttpGet("summary")]
    [EndpointName("getCollectionSummary")]
    [EndpointSummary(
        "Özet kartlar (dört rol; spec 0012 Req 4): bu ayın gerçekleşmesi, geciken ve bekleyen; süzgeçten bağımsız"
    )]
    [ProducesResponseType<CollectionSummaryBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    public async Task<ActionResult<CollectionSummaryBody>> Summary(
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(new GetCollectionSummaryQuery(), cancellationToken);
        return Ok(CollectionSummaryBody.From(result));
    }

    [HttpGet("{id:guid}")]
    [EndpointName("getRevenueLine")]
    [EndpointSummary("Satır ayrıntısı ve geçmişi (dört rol)")]
    [ProducesResponseType<RevenueLineDetailBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<ActionResult<RevenueLineDetailBody>> Get(
        Guid id,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(new GetRevenueLineQuery(id), cancellationToken);
        return Ok(RevenueLineDetailBody.From(result));
    }

    [HttpGet("{id:guid}/collect-preview")]
    [EndpointName("previewCollection")]
    [EndpointSummary(
        "Tahsilat önizlemesi (Sahip, Finans; spec 0012 Req 7): kalan tutar ve gerçekleşme ayı; hiçbir şey yazılmaz"
    )]
    [ProducesResponseType<CollectPreviewBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<CollectPreviewBody>> CollectPreview(
        Guid id,
        // string?: boş tutar örtük [Required]'a takılmadan doğrulayıcıya ulaşır (F-2; Known traps).
        [FromQuery, BindRequired] string? amount,
        [FromQuery, BindRequired] DateOnly date,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new GetCollectPreviewQuery(id, amount ?? string.Empty, date),
            cancellationToken
        );
        return Ok(CollectPreviewBody.From(result));
    }

    [HttpPost("{id:guid}/collect")]
    [EndpointName("collectRevenueLine")]
    [EndpointSummary(
        "Tahsilat kaydı (Sahip, Finans; spec 0012): tam ya da kısmi (satırı böler); satır, kalan satır ve olaylar tek işlemde"
    )]
    [ProducesResponseType<RevenueLineDetailBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<RevenueLineDetailBody>> Collect(
        Guid id,
        [FromBody] CollectRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CollectRevenueLineCommand(
                id,
                request.Amount,
                request.Date,
                request.Note,
                request.Version
            ),
            cancellationToken
        );
        return Ok(RevenueLineDetailBody.From(result));
    }

    [HttpPost("{id:guid}/reverse-collection")]
    [EndpointName("reverseRevenueLineCollection")]
    [EndpointSummary(
        "Tahsilatı geri alma (Sahip, Finans; spec 0013): gerekçeli; satır, geri alma kaydı ve olay tek işlemde"
    )]
    [ProducesResponseType<RevenueLineDetailBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<RevenueLineDetailBody>> ReverseCollection(
        Guid id,
        [FromBody] ReverseCollectionRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new ReverseCollectionCommand(id, request.Reason, request.Version),
            cancellationToken
        );
        return Ok(RevenueLineDetailBody.From(result));
    }
}
