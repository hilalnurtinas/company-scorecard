using CompanyScorecard.Application.Features.Quotes.ShareLinks;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

/// <summary>
/// Müşteri teklif bağlantısı, iç taraf (spec 0029 Req 1–3, 7). Oluşturma ve geri alma Sahip ve Satış; durum dört rol.
/// Başka kurumun teklifi "bulunamadı". Bağlantı yalnız oluşturma yanıtında döner ve loglanmaz.
/// </summary>
[ApiController]
[Authorize]
[Route("api/quotes/{id:guid}/share-link")]
public sealed class QuoteShareLinksController(ISender sender) : ControllerBase
{
    [HttpPost]
    [EndpointName("createQuoteShareLink")]
    [EndpointSummary(
        "Müşteri bağlantısı oluştur ya da yenile (Sahip, Satış; yalnız GÖNDERİLDİ; spec 0029)"
    )]
    [ProducesResponseType<QuoteShareLinkCreatedBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<QuoteShareLinkCreatedBody>> Create(
        Guid id,
        CancellationToken cancellationToken
    )
    {
        var created = await sender.Send(new CreateQuoteShareLinkCommand(id), cancellationToken);
        return Ok(QuoteShareLinkCreatedBody.From(created));
    }

    [HttpGet]
    [EndpointName("getQuoteShareLink")]
    [EndpointSummary("Etkin müşteri bağlantısının durumu (dört rol; yoksa 204; spec 0029)")]
    [ProducesResponseType<QuoteShareLinkStatusBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<ActionResult<QuoteShareLinkStatusBody>> Get(
        Guid id,
        CancellationToken cancellationToken
    )
    {
        var status = await sender.Send(new GetQuoteShareLinkQuery(id), cancellationToken);
        return status is null ? NoContent() : Ok(QuoteShareLinkStatusBody.From(status));
    }

    [HttpDelete]
    [EndpointName("revokeQuoteShareLink")]
    [EndpointSummary("Müşteri bağlantısını geri al (Sahip, Satış; spec 0029)")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<IActionResult> Revoke(Guid id, CancellationToken cancellationToken)
    {
        await sender.Send(new RevokeQuoteShareLinkCommand(id), cancellationToken);
        return NoContent();
    }
}
