using CompanyScorecard.Application.Features.Expenses.Commands;
using CompanyScorecard.Application.Features.Expenses.Queries;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

/// <summary>
/// Giderler (spec 0019). Kurum yalnız oturumdan belirlenir. Okuma dört role açık; değişiklik Sahip ve Finans
/// (komutların rol listesi). Gider gerçekleşme değildir: bu uçlar gelir tarafına dokunmaz (değişmez 1).
/// </summary>
[ApiController]
[Authorize]
[Route("api/expenses")]
public sealed class ExpensesController(ISender sender) : ControllerBase
{
    [HttpGet]
    [EndpointName("getExpenseMonth")]
    [EndpointSummary("Ayın giderleri, önerileri ve kategori özeti (dört rol; spec 0019)")]
    [ProducesResponseType<ExpenseMonthBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<ActionResult<ExpenseMonthBody>> GetMonth(
        [FromQuery] string? period,
        CancellationToken cancellationToken
    ) =>
        Ok(
            ExpenseMonthBody.From(
                await sender.Send(new GetExpenseMonthQuery(period), cancellationToken)
            )
        );

    [HttpPost]
    [EndpointName("createExpense")]
    [EndpointSummary(
        "Gider ekle (Sahip, Finans; spec 0019): isteğe bağlı aylık tekrar; gider, kural ve olay tek işlemde"
    )]
    [ProducesResponseType<ExpenseBody>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<ActionResult<ExpenseBody>> Create(
        [FromBody] CreateExpenseRequest request,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new CreateExpenseCommand(
                request.Date,
                request.CategoryId,
                request.Amount,
                request.Description,
                request.RepeatMonthly,
                request.EndPeriod
            ),
            cancellationToken
        );
        return Created($"/api/expenses/{result.Id}", ExpenseBody.From(result));
    }

    [HttpPut("{id:guid}")]
    [EndpointName("updateExpense")]
    [EndpointSummary("Gideri değiştir (Sahip, Finans; spec 0019)")]
    [ProducesResponseType<ExpenseBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<ExpenseBody>> Update(
        Guid id,
        [FromBody] UpdateExpenseRequest request,
        CancellationToken cancellationToken
    ) =>
        Ok(
            ExpenseBody.From(
                await sender.Send(
                    new UpdateExpenseCommand(
                        id,
                        request.Date,
                        request.CategoryId,
                        request.Amount,
                        request.Description,
                        request.Version
                    ),
                    cancellationToken
                )
            )
        );

    [HttpDelete("{id:guid}")]
    [EndpointName("deleteExpense")]
    [EndpointSummary("Gideri sil (Sahip, Finans; spec 0019)")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<IActionResult> Delete(
        Guid id,
        [FromQuery] uint? version,
        CancellationToken cancellationToken
    )
    {
        await sender.Send(new DeleteExpenseCommand(id, version), cancellationToken);
        return NoContent();
    }
}
