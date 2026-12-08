using CompanyScorecard.Application.Features.Quotes.Commands.CreateQuote;
using CompanyScorecard.Application.Features.Quotes.Commands.UpdateQuote;
using CompanyScorecard.Application.Features.Quotes.Queries.GetQuote;
using CompanyScorecard.Application.Features.Quotes.Queries.ListQuotes;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

/// <summary>
/// Teklifler (spec 0006). Kurum yalnız oturumdan belirlenir; başka kurumun teklifi, müşterisi ya da
/// kullanıcısı "bulunamadı" yanıtıyla aynıdır. Yazma yalnız Sahip ve Satış (komutların rol listesi).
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
    [ProducesResponseType<QuotePageBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    public async Task<ActionResult<QuotePageBody>> List(
        [FromQuery] string? search,
        [FromQuery] Guid? customerId,
        CancellationToken cancellationToken,
        [FromQuery] int page = 1
    )
    {
        var result = await sender.Send(
            new ListQuotesQuery(search, customerId, null, page),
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
    [EndpointSummary("TASLAK teklifi düzenle (Sahip, Satış); version açıldığı andaki sürümdür")]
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
}
