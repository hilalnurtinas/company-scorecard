using CompanyScorecard.Application.Common.Import;
using CompanyScorecard.Application.Features.Imports.Expenses;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using CompanyScorecard.WebAPI.Import;
using CompanyScorecard.WebAPI.OpenApi;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

/// <summary>
/// Excel'den gider aktarımı (spec 0023; hassas alan 5, 2). Sahip ve Finans (komutların rol listesi). Gövde
/// müşteri aktarımıyla aynı yoldan, form bağlamasız ve yalnız bellekte okunur (<see cref="MultipartUpload"/>);
/// eylemler parametresizdir. Açıklama ve dosya adı loglanmaz (KVKK).
/// </summary>
[ApiController]
[Authorize]
[Route("api/expense-imports")]
public sealed class ExpenseImportsController(ISender sender) : ControllerBase
{
    private const long MaxRequestBytes = 6L * 1024 * 1024;
    private const string ConfirmDuplicatesQuery = "confirmDuplicates";
    private const string XlsxContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    [HttpGet("template")]
    [EndpointName("getExpenseImportTemplate")]
    [EndpointSummary("Gider aktarım şablonu (.xlsx; Sahip, Finans)")]
    [ProducesResponseType<Stream>(StatusCodes.Status200OK, XlsxContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    public async Task<IActionResult> Template(CancellationToken cancellationToken)
    {
        var bytes = await sender.Send(new GetExpenseImportTemplateQuery(), cancellationToken);
        return File(bytes, XlsxContentType, "gider-sablonu.xlsx");
    }

    [HttpPost("preview")]
    [EndpointName("previewExpenseImport")]
    [EndpointSummary(
        "Gider aktarım önizlemesi: dosyayı doğrular, hiçbir şey yazmaz (Sahip, Finans)"
    )]
    [SingleFileUpload]
    [DisableFormValueModelBinding]
    [RequestSizeLimit(MaxRequestBytes)]
    [ProducesResponseType<ExpenseImportPreviewBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    public async Task<ActionResult<ExpenseImportPreviewBody>> Preview()
    {
        var result = await sender.Send(
            new PreviewExpenseImportCommand(ReadUploadAsync),
            HttpContext.RequestAborted
        );
        return Ok(ExpenseImportPreviewBody.From(result));
    }

    [HttpPost]
    [EndpointName("importExpenses")]
    [EndpointSummary(
        "Giderleri aktarır: yeniden doğrular, hep-ya-hiç yazar; geçersiz satır ya da onaysız olası tekrar 422 (Sahip, Finans)"
    )]
    [SingleFileUpload(BooleanQuery = ConfirmDuplicatesQuery)]
    [DisableFormValueModelBinding]
    [RequestSizeLimit(MaxRequestBytes)]
    [ProducesResponseType<ExpenseImportResultBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ExpenseImportResultBody>(
        StatusCodes.Status422UnprocessableEntity,
        "application/json"
    )]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    public async Task<ActionResult<ExpenseImportResultBody>> Import()
    {
        // Parametresiz eylem (form bağlaması yok): sorgu bayrağı elle okunur.
        var confirm = bool.TryParse(Request.Query[ConfirmDuplicatesQuery], out var value) && value;
        var result = await sender.Send(
            new ImportExpensesCommand(ReadUploadAsync, confirm),
            HttpContext.RequestAborted
        );
        var body = ExpenseImportResultBody.From(result);
        return result.Imported ? Ok(body) : UnprocessableEntity(body);
    }

    private Task<ImportUpload> ReadUploadAsync(CancellationToken cancellationToken) =>
        MultipartUpload.ReadAsync(Request, cancellationToken);
}
