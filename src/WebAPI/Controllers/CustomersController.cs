using CompanyScorecard.Application.Features.Customers.Commands.CreateCustomer;
using CompanyScorecard.Application.Features.Customers.Commands.UpdateCustomer;
using CompanyScorecard.Application.Features.Customers.Queries.GetCustomer;
using CompanyScorecard.Application.Features.Customers.Queries.ListCustomers;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

/// <summary>
/// Müşteri kartları (spec 0005). Kurum yalnız oturumdan belirlenir; başka kurumun kartı "bulunamadı"
/// yanıtıyla aynıdır. Yazma yalnız Sahip ve Satış (komutların rol listesi).
/// </summary>
[ApiController]
[Authorize]
[Route("api/customers")]
public sealed class CustomersController(ISender sender) : ControllerBase
{
    [HttpGet]
    [EndpointName("listCustomers")]
    [EndpointSummary(
        "Kurumun müşterileri: unvana göre Türkçe alfabe sırası, 50'lik sayfa, Türkçe karaktere duyarsız arama"
    )]
    [ProducesResponseType<CustomerPageBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    public async Task<ActionResult<CustomerPageBody>> List(
        [FromQuery] string? search,
        CancellationToken cancellationToken,
        [FromQuery] int page = 1
    )
    {
        var result = await sender.Send(new ListCustomersQuery(search, page), cancellationToken);
        return Ok(
            new CustomerPageBody
            {
                Items = [.. result.Items.Select(CustomerBody.From)],
                Total = result.Total,
                Page = result.Page,
                PageSize = result.PageSize,
            }
        );
    }

    [HttpPost]
    [EndpointName("createCustomer")]
    [EndpointSummary("Yeni müşteri kartı (Sahip, Satış)")]
    [ProducesResponseType<CustomerBody>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<CustomerBody>> Create(
        [FromBody] CreateCustomerRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CreateCustomerCommand(
                request.Title,
                request.ContactName,
                request.Email,
                request.Phone,
                request.Tags
            ),
            cancellationToken
        );
        return Created($"/api/customers/{result.Id}", CustomerBody.From(result));
    }

    [HttpGet("{id:guid}")]
    [EndpointName("getCustomer")]
    [EndpointSummary("Müşteri kartı")]
    [ProducesResponseType<CustomerBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<ActionResult<CustomerBody>> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetCustomerQuery(id), cancellationToken);
        return Ok(CustomerBody.From(result));
    }

    [HttpPut("{id:guid}")]
    [EndpointName("updateCustomer")]
    [EndpointSummary("Müşteri kartını düzenle (Sahip, Satış); version açıldığı andaki sürümdür")]
    [ProducesResponseType<CustomerBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<CustomerBody>> Update(
        Guid id,
        [FromBody] UpdateCustomerRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new UpdateCustomerCommand(
                id,
                request.Title,
                request.ContactName,
                request.Email,
                request.Phone,
                request.Tags,
                request.Version
            ),
            cancellationToken
        );
        return Ok(CustomerBody.From(result));
    }
}
