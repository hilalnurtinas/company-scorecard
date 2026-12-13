using CompanyScorecard.Application.Features.Quotes.ShareLinks;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

/// <summary>
/// Müşteri sayfası (spec 0029 Req 4–6; anonim; ADR-0010). Bağlantı yalnız istek gövdesinde gelir: yol ve sorgu dizesi
/// istek loglarına düşer. Açılış kaydedilmez. Geçersiz her bağlantı aynı 404 yanıtını alır. Tek yazma müşteri kararıdır
/// (spec 0030, ADR-0010 güncellemesi).
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/shared-quotes")]
public sealed class SharedQuotesController(ISender sender) : ControllerBase
{
    private const string PdfContentType = "application/pdf";

    [HttpPost("view")]
    [EndpointName("viewSharedQuote")]
    [EndpointSummary("Müşteri bağlantısının teklif sayfası (anonim; spec 0029)")]
    [ProducesResponseType<SharedQuoteBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<ActionResult<SharedQuoteBody>> View(
        [FromBody] SharedQuoteRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(new GetSharedQuoteQuery(request.Token), cancellationToken);
        return Ok(SharedQuoteBody.From(result));
    }

    [HttpPost("decision")]
    [EndpointName("decideSharedQuote")]
    [EndpointSummary("Müşteri bağlantısından onay ya da red (anonim; spec 0030)")]
    [ProducesResponseType<SharedQuoteDecisionResultBody>(
        StatusCodes.Status200OK,
        "application/json"
    )]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<ActionResult<SharedQuoteDecisionResultBody>> Decide(
        [FromBody] SharedQuoteDecisionRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new DecideSharedQuoteCommand(
                request.Token,
                request.ToKind(),
                request.Name,
                request.Reason,
                request.Confirmed
            ),
            cancellationToken
        );
        return Ok(SharedQuoteDecisionResultBody.From(result));
    }

    [HttpPost("pdf")]
    [EndpointName("getSharedQuotePdf")]
    [EndpointSummary("Müşteri bağlantısının bağlı sürüm PDF'i (anonim; spec 0029)")]
    [ProducesResponseType<Stream>(StatusCodes.Status200OK, PdfContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<IActionResult> Pdf(
        [FromBody] SharedQuoteRequest request,
        CancellationToken cancellationToken
    )
    {
        var pdf = await sender.Send(new GetSharedQuotePdfQuery(request.Token), cancellationToken);
        return File(pdf.Content, PdfContentType, pdf.FileName);
    }
}
