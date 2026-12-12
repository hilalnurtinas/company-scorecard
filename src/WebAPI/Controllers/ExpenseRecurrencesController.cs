using CompanyScorecard.Application.Features.Expenses.Commands;
using CompanyScorecard.Application.Features.Expenses.Queries;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

/// <summary>
/// Aylık tekrar kuralları ve önerileri (spec 0019 Req 6–8). Okuma dört role açık; onay, atlama, düzenleme ve
/// bitirme Sahip ve Finans. Öneri saklanmaz; ay ve kural yolda verilir.
/// </summary>
[ApiController]
[Authorize]
[Route("api/expense-recurrences")]
public sealed class ExpenseRecurrencesController(ISender sender) : ControllerBase
{
    [HttpGet("{id:guid}")]
    [EndpointName("getExpenseRecurrence")]
    [EndpointSummary("Tekrarlı gider kuralı (dört rol; spec 0019)")]
    [ProducesResponseType<ExpenseRecurrenceBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    public async Task<ActionResult<ExpenseRecurrenceBody>> Get(
        Guid id,
        CancellationToken cancellationToken
    ) =>
        Ok(
            ExpenseRecurrenceBody.From(
                await sender.Send(new GetExpenseRecurrenceQuery(id), cancellationToken)
            )
        );

    [HttpPut("{id:guid}")]
    [EndpointName("updateExpenseRecurrence")]
    [EndpointSummary(
        "Tekrarı düzenle (Sahip, Finans; spec 0019): yalnız onaylanmamış önerilere uygulanır"
    )]
    [ProducesResponseType<ExpenseRecurrenceBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<ExpenseRecurrenceBody>> Update(
        Guid id,
        [FromBody] UpdateExpenseRecurrenceRequest request,
        CancellationToken cancellationToken
    ) =>
        Ok(
            ExpenseRecurrenceBody.From(
                await sender.Send(
                    new UpdateExpenseRecurrenceCommand(
                        id,
                        request.CategoryId,
                        request.Amount,
                        request.Description,
                        request.EndPeriod,
                        request.Version
                    ),
                    cancellationToken
                )
            )
        );

    [HttpPost("{id:guid}/end")]
    [EndpointName("endExpenseRecurrence")]
    [EndpointSummary("Tekrarı bitir (Sahip, Finans; spec 0019): verilen ay son aydır")]
    [ProducesResponseType<ExpenseRecurrenceBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<ExpenseRecurrenceBody>> End(
        Guid id,
        [FromBody] EndExpenseRecurrenceRequest request,
        CancellationToken cancellationToken
    ) =>
        Ok(
            ExpenseRecurrenceBody.From(
                await sender.Send(
                    new EndExpenseRecurrenceCommand(id, request.Period, request.Version),
                    cancellationToken
                )
            )
        );

    [HttpPost("{id:guid}/periods/{period}/confirm")]
    [EndpointName("confirmExpenseSuggestion")]
    [EndpointSummary(
        "Öneriyi onayla (Sahip, Finans; spec 0019): o ayın gideri önerideki değerlerle eklenir"
    )]
    [ProducesResponseType<ExpenseBody>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<ExpenseBody>> Confirm(
        Guid id,
        string period,
        CancellationToken cancellationToken
    )
    {
        var result = await sender.Send(
            new ConfirmExpenseSuggestionCommand(id, period),
            cancellationToken
        );
        return Created($"/api/expenses/{result.Id}", ExpenseBody.From(result));
    }

    [HttpPost("{id:guid}/periods/{period}/skip")]
    [EndpointName("skipExpenseSuggestion")]
    [EndpointSummary("Öneriyi bu ay atla (Sahip, Finans; spec 0019)")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status404NotFound, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<IActionResult> Skip(
        Guid id,
        string period,
        CancellationToken cancellationToken
    )
    {
        await sender.Send(new SkipExpenseSuggestionCommand(id, period), cancellationToken);
        return NoContent();
    }
}
