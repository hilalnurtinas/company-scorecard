using CompanyScorecard.Application.Features.Expenses.Commands;
using CompanyScorecard.Application.Features.Expenses.Queries;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

/// <summary>Kurum tanımlı gider kategorileri (spec 0019 Req 5). Okuma dört role açık; değişiklik Sahip ve Finans.</summary>
[ApiController]
[Authorize]
[Route("api/expense-categories")]
public sealed class ExpenseCategoriesController(ISender sender) : ControllerBase
{
    [HttpGet]
    [EndpointName("getExpenseCategories")]
    [EndpointSummary("Kurumun gider kategorileri ve kullanım sayıları (dört rol; spec 0019)")]
    [ProducesResponseType<ExpenseCategoryListBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    public async Task<ActionResult<ExpenseCategoryListBody>> List(
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(new GetExpenseCategoriesQuery(), cancellationToken);
        return Ok(
            new ExpenseCategoryListBody
            {
                Categories = [.. result.Select(ExpenseCategoryBody.From)],
            }
        );
    }

    [HttpPost]
    [EndpointName("createExpenseCategory")]
    [EndpointSummary("Kategori ekle (Sahip, Finans; spec 0019)")]
    [ProducesResponseType<ExpenseCategoryBody>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<ExpenseCategoryBody>> Create(
        [FromBody] SaveExpenseCategoryRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CreateExpenseCategoryCommand(request.Name),
            cancellationToken
        );
        return Created($"/api/expense-categories/{result.Id}", ExpenseCategoryBody.From(result));
    }

    [HttpPut("{id:guid}")]
    [EndpointName("renameExpenseCategory")]
    [EndpointSummary("Kategoriyi yeniden adlandır (Sahip, Finans; spec 0019)")]
    [ProducesResponseType<ExpenseCategoryBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<ExpenseCategoryBody>> Rename(
        Guid id,
        [FromBody] SaveExpenseCategoryRequest request,
        CancellationToken cancellationToken
    ) =>
        Ok(
            ExpenseCategoryBody.From(
                await sender.Send(
                    new RenameExpenseCategoryCommand(id, request.Name),
                    cancellationToken
                )
            )
        );

    [HttpDelete("{id:guid}")]
    [EndpointName("deleteExpenseCategory")]
    [EndpointSummary("Kullanılmayan kategoriyi sil (Sahip, Finans; spec 0019)")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await sender.Send(new DeleteExpenseCategoryCommand(id), cancellationToken);
        return NoContent();
    }
}
