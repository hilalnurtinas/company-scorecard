using CompanyScorecard.Application.Common.Import;
using CompanyScorecard.Application.Features.Imports.Quotes;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using CompanyScorecard.WebAPI.Import;
using CompanyScorecard.WebAPI.OpenApi;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

/// <summary>
/// Excel'den açık teklif aktarımı (spec 0022; hassas alan 5, 2). Sahip ve Satış (komutların rol listesi). Gövde
/// müşteri aktarımıyla aynı yoldan, form bağlamasız ve yalnız bellekte okunur (<see cref="MultipartUpload"/>);
/// eylemler parametresizdir. Konu, not, sorumlu e-postası ve dosya adı loglanmaz (KVKK).
/// </summary>
[ApiController]
[Authorize]
[Route("api/quote-imports")]
public sealed class QuoteImportsController(ISender sender) : ControllerBase
{
    private const long MaxRequestBytes = 6L * 1024 * 1024;
    private const string ConfirmDuplicatesQuery = "confirmDuplicates";
    private const string XlsxContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    [HttpGet("template")]
    [EndpointName("getQuoteImportTemplate")]
    [EndpointSummary("Teklif aktarım şablonu (.xlsx; Sahip, Satış)")]
    [ProducesResponseType<Stream>(StatusCodes.Status200OK, XlsxContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    public async Task<IActionResult> Template(CancellationToken cancellationToken)
    {
        var bytes = await sender.Send(new GetQuoteImportTemplateQuery(), cancellationToken);
        return File(bytes, XlsxContentType, "teklif-sablonu.xlsx");
    }

    [HttpPost("preview")]
    [EndpointName("previewQuoteImport")]
    [EndpointSummary(
        "Teklif aktarım önizlemesi: dosyayı doğrular, hiçbir şey yazmaz (Sahip, Satış)"
    )]
    [SingleFileUpload]
    [DisableFormValueModelBinding]
    [RequestSizeLimit(MaxRequestBytes)]
    [ProducesResponseType<QuoteImportPreviewBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    public async Task<ActionResult<QuoteImportPreviewBody>> Preview()
    {
        var result = await sender.Send(
            new PreviewQuoteImportCommand(ReadUploadAsync),
            HttpContext.RequestAborted
        );
        return Ok(QuoteImportPreviewBody.From(result));
    }

    [HttpPost]
    [EndpointName("importQuotes")]
    [EndpointSummary(
        "Açık teklifleri aktarır: yeniden doğrular, hep-ya-hiç yazar; geçersiz satır ya da onaysız olası tekrar 422 (Sahip, Satış)"
    )]
    [SingleFileUpload(BooleanQuery = ConfirmDuplicatesQuery)]
    [DisableFormValueModelBinding]
    [RequestSizeLimit(MaxRequestBytes)]
    [ProducesResponseType<QuoteImportResultBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<QuoteImportResultBody>(
        StatusCodes.Status422UnprocessableEntity,
        "application/json"
    )]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    public async Task<ActionResult<QuoteImportResultBody>> Import()
    {
        // Parametresiz eylem (form bağlaması yok): sorgu bayrağı elle okunur.
        var confirm = bool.TryParse(Request.Query[ConfirmDuplicatesQuery], out var value) && value;
        var result = await sender.Send(
            new ImportQuotesCommand(ReadUploadAsync, confirm),
            HttpContext.RequestAborted
        );
        var body = QuoteImportResultBody.From(result);
        return result.Imported ? Ok(body) : UnprocessableEntity(body);
    }

    private Task<ImportUpload> ReadUploadAsync(CancellationToken cancellationToken) =>
        MultipartUpload.ReadAsync(Request, cancellationToken);
}
