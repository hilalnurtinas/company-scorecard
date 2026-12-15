using CompanyScorecard.Application.Features.Jobs.Queries.GetJobForQuote;
using CompanyScorecard.Application.Features.Quotes.Commands.CreateQuote;
using CompanyScorecard.Application.Features.Quotes.Commands.TransitionQuote;
using CompanyScorecard.Application.Features.Quotes.Commands.UpdateQuote;
using CompanyScorecard.Application.Features.Quotes.Commands.WinQuote;
using CompanyScorecard.Application.Features.Quotes.Queries.GetQuote;
using CompanyScorecard.Application.Features.Quotes.Queries.GetQuoteCustomerDecisions;
using CompanyScorecard.Application.Features.Quotes.Queries.GetQuoteHistory;
using CompanyScorecard.Application.Features.Quotes.Queries.GetQuoteRevisionPdf;
using CompanyScorecard.Application.Features.Quotes.Queries.GetQuoteRevisions;
using CompanyScorecard.Application.Features.Quotes.Queries.GetQuoteSummary;
using CompanyScorecard.Application.Features.Quotes.Queries.GetWinPreview;
using CompanyScorecard.Application.Features.Quotes.Queries.ListQuotes;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

/// <summary>
/// Teklifler (spec 0006) ve durum geçişleri, geçmiş, açık hat özeti (spec 0007); revizyon zinciri ve
/// sürümler (spec 0008); kazanma, önizlemesi ve teklifin işi (spec 0011). Kurum yalnız oturumdan
/// belirlenir; başka kurumun teklifi, müşterisi ya da kullanıcısı "bulunamadı" yanıtıyla aynıdır. Yazma
/// yalnız Sahip ve Satış (komutların rol listesi).
/// </summary>
[ApiController]
[Authorize]
[Route("api/quotes")]
public sealed class QuotesController(ISender sender) : ControllerBase
{
    [HttpGet]
    [EndpointName("listQuotes")]
    [EndpointSummary(
        "Kurumun teklifleri: son değişiklik sırası, 50'lik sayfa, Türkçe karaktere duyarsız arama (no, müşteri, konu), müşteri süzgeci"
    )]
    [EndpointDescription("status: all (varsayılan) · open · draft · sent · lost · abandoned · won")]
    [ProducesResponseType<QuotePageBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    public async Task<ActionResult<QuotePageBody>> List(
        [FromQuery] string? search,
        [FromQuery] Guid? customerId,
        [FromQuery] string? status,
        CancellationToken cancellationToken,
        [FromQuery] int page = 1
    )
    {
        var result = await sender.Send(
            new ListQuotesQuery(search, customerId, status, page),
            cancellationToken
        );
        return Ok(
            new QuotePageBody
            {
                Items = [.. result.Items.Select(QuoteBody.From)],
                Total = result.Total,
                Page = result.Page,
                PageSize = result.PageSize,
            }
        );
    }

    [HttpPost]
    [EndpointName("createQuote")]
    [EndpointSummary("Yeni teklif: TASLAK, R0, TKF-YYYY-NNN (Sahip, Satış)")]
    [ProducesResponseType<QuoteBody>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<ActionResult<QuoteBody>> Create(
        [FromBody] CreateQuoteRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CreateQuoteCommand(
                request.CustomerId,
                request.Subject,
                request.Amount,
                request.QuoteDate,
                request.ValidUntil,
                request.AssigneeId,
                request.Note
            ),
            cancellationToken
        );
        return Created($"/api/quotes/{result.Id}", QuoteBody.From(result));
    }

    [HttpGet("{id:guid}")]
    [EndpointName("getQuote")]
    [EndpointSummary("Teklif")]
    [ProducesResponseType<QuoteBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<ActionResult<QuoteBody>> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetQuoteQuery(id), cancellationToken);
        return Ok(QuoteBody.From(result));
    }

    [HttpPut("{id:guid}")]
    [EndpointName("updateQuote")]
    [EndpointSummary(
        "TASLAK teklifi ya da REVİZYONDA teklifin taslak sürümünü düzenle (Sahip, Satış); version açıldığı andaki sürümdür"
    )]
    [ProducesResponseType<QuoteBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<QuoteBody>> Update(
        Guid id,
        [FromBody] UpdateQuoteRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new UpdateQuoteCommand(
                id,
                request.CustomerId,
                request.Subject,
                request.Amount,
                request.QuoteDate,
                request.ValidUntil,
                request.AssigneeId,
                request.Note,
                request.Version
            ),
            cancellationToken
        );
        return Ok(QuoteBody.From(result));
    }

    [HttpGet("summary")]
    [EndpointName("getQuoteSummary")]
    [EndpointSummary("Açık hat özeti (GÖNDERİLDİ + REVİZYONDA); müşteri süzgecine uyar")]
    [ProducesResponseType<QuoteSummaryBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    public async Task<ActionResult<QuoteSummaryBody>> Summary(
        [FromQuery] Guid? customerId,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(new GetQuoteSummaryQuery(customerId), cancellationToken);
        return Ok(QuoteSummaryBody.From(result));
    }

    [HttpPost("{id:guid}/transitions")]
    [EndpointName("transitionQuote")]
    [EndpointSummary("Teklif durum geçişi (Sahip, Satış): sent · revised · lost · abandoned")]
    [ProducesResponseType<QuoteBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<QuoteBody>> Transition(
        Guid id,
        [FromBody] TransitionQuoteRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new TransitionQuoteCommand(
                id,
                request.Target,
                request.Date,
                request.LossReason,
                request.Note,
                request.Version
            ),
            cancellationToken
        );
        return Ok(QuoteBody.From(result));
    }

    [HttpGet("{id:guid}/history")]
    [EndpointName("getQuoteHistory")]
    [EndpointSummary("Teklifin olay kaydı, eskiden yeniye")]
    [ProducesResponseType<IReadOnlyList<QuoteEventBody>>(
        StatusCodes.Status200OK,
        "application/json"
    )]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<ActionResult<IReadOnlyList<QuoteEventBody>>> History(
        Guid id,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(new GetQuoteHistoryQuery(id), cancellationToken);
        return Ok(result.Select(QuoteEventBody.From).ToList());
    }

    [HttpGet("{id:guid}/customer-decisions")]
    [EndpointName("getQuoteCustomerDecisions")]
    [EndpointSummary("Teklifin müşteri kararları ve bekleyen sürüm (spec 0030)")]
    [ProducesResponseType<QuoteCustomerDecisionsBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<ActionResult<QuoteCustomerDecisionsBody>> CustomerDecisions(
        Guid id,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(new GetQuoteCustomerDecisionsQuery(id), cancellationToken);
        return Ok(QuoteCustomerDecisionsBody.From(result));
    }

    [HttpGet("{id:guid}/revisions")]
    [EndpointName("listQuoteRevisions")]
    [EndpointSummary("Teklifin sürümleri, R0'dan başlayarak")]
    [ProducesResponseType<IReadOnlyList<QuoteRevisionBody>>(
        StatusCodes.Status200OK,
        "application/json"
    )]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<ActionResult<IReadOnlyList<QuoteRevisionBody>>> Revisions(
        Guid id,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(new GetQuoteRevisionsQuery(id), cancellationToken);
        return Ok(result.Select(QuoteRevisionBody.From).ToList());
    }

    [HttpGet("{id:guid}/revisions/{no:int}")]
    [EndpointName("getQuoteRevision")]
    [EndpointSummary("Tek sürüm (salt okunur)")]
    [ProducesResponseType<QuoteRevisionBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<ActionResult<QuoteRevisionBody>> Revision(
        Guid id,
        int no,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(new GetQuoteRevisionQuery(id, no), cancellationToken);
        return Ok(QuoteRevisionBody.From(result));
    }

    /// <summary>
    /// Sürümün PDF'i (spec 0027; dört rol): ek olarak iner, dosya adı ASCII (<c>TKF-2026-014-R1.pdf</c>,
    /// gönderilmemiş sürümde <c>-TASLAK</c>). Başka kurumun teklifi ya da olmayan sürüm 404. Hiçbir şey yazmaz.
    /// </summary>
    [HttpGet("{id:guid}/revisions/{no:int}/pdf")]
    [EndpointName("getQuoteRevisionPdf")]
    [EndpointSummary("Sürümün PDF belgesi (dört rol; spec 0027)")]
    [ProducesResponseType<Stream>(StatusCodes.Status200OK, PdfContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<IActionResult> RevisionPdf(
        Guid id,
        int no,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(new GetQuoteRevisionPdfQuery(id, no), cancellationToken);
        return File(result.Content, PdfContentType, result.FileName);
    }

    private const string PdfContentType = "application/pdf";

    [HttpPost("{id:guid}/win")]
    [EndpointName("winQuote")]
    [EndpointSummary(
        "Teklifi kazan ve iş aç (Sahip, Satış; spec 0011): geçiş, iş, gelir planı ve olay tek işlemde"
    )]
    [ProducesResponseType<QuoteBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<QuoteBody>> Win(
        Guid id,
        [FromBody] WinQuoteRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new WinQuoteCommand(
                id,
                request.Date,
                request.Template,
                request.Installments,
                request.StartPeriod,
                ManualAllocationLineBody.ToRequest(request.Lines),
                request.Version
            ),
            cancellationToken
        );
        return Ok(QuoteBody.From(result));
    }

    [HttpPost("{id:guid}/win-preview")]
    [EndpointName("previewQuoteWin")]
    [EndpointSummary(
        "Kazanma gelir planı önizlemesi (Sahip, Satış; spec 0011 Req 6, spec 0032 plan R2): hiçbir şey yazılmaz"
    )]
    [ProducesResponseType<AllocationPreviewBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<AllocationPreviewBody>> WinPreview(
        Guid id,
        [FromBody] WinPreviewRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new GetWinPreviewQuery(
                id,
                request.Date,
                request.Template,
                request.Installments,
                request.StartPeriod,
                ManualAllocationLineBody.ToRequest(request.Lines)
            ),
            cancellationToken
        );
        return Ok(AllocationPreviewBody.From(result));
    }

    [HttpGet("{id:guid}/job")]
    [EndpointName("getQuoteJob")]
    [EndpointSummary("Kazanılmış teklifin işi ve gelir planı (tüm roller; spec 0011 Req 13)")]
    [ProducesResponseType<JobBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<ActionResult<JobBody>> Job(Guid id, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetJobForQuoteQuery(id), cancellationToken);
        return Ok(JobBody.From(result));
    }
}
