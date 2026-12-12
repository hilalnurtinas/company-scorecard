using CompanyScorecard.Application.Features.Imports.Customers;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

/// <summary>
/// Excel'den müşteri aktarımı (spec 0021; hassas alan 5). Sahip ve Satış (komutların rol listesi). Dosya diske
/// yazılmaz, istek bitince bellekten atılır; hücre içeriği ve dosya adı loglanmaz (KVKK). İstek gövdesi 5 MB
/// dosya + biçim payıyla sınırlıdır; 5 MB'tan büyük dosya uygulamada "Dosya 5 MB'tan büyük." ile reddedilir.
/// </summary>
[ApiController]
[Authorize]
[Route("api/customer-imports")]
public sealed class CustomerImportsController(ISender sender) : ControllerBase
{
    private const long MaxRequestBytes = 6L * 1024 * 1024;
    private const string XlsxContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    [HttpGet("template")]
    [EndpointName("getCustomerImportTemplate")]
    [EndpointSummary("Müşteri aktarım şablonu (.xlsx; Sahip, Satış)")]
    [ProducesResponseType<Stream>(StatusCodes.Status200OK, XlsxContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    public async Task<IActionResult> Template(CancellationToken cancellationToken)
    {
        var bytes = await sender.Send(new GetCustomerImportTemplateQuery(), cancellationToken);
        return File(bytes, XlsxContentType, "musteri-sablonu.xlsx");
    }

    [HttpPost("preview")]
    [EndpointName("previewCustomerImport")]
    [EndpointSummary("Aktarım önizlemesi: dosyayı doğrular, hiçbir şey yazmaz (Sahip, Satış)")]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
    [ProducesResponseType<CustomerImportPreviewBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    public async Task<ActionResult<CustomerImportPreviewBody>> Preview(
        IFormFile file,
        CancellationToken cancellationToken
    )
    {
        await using var stream = file.OpenReadStream();
        var result = await sender.Send(
            new PreviewCustomerImportCommand(stream, file.Length),
            cancellationToken
        );
        return Ok(CustomerImportPreviewBody.From(result));
    }

    [HttpPost]
    [EndpointName("importCustomers")]
    [EndpointSummary(
        "Müşterileri aktarır: yeniden doğrular, hep-ya-hiç yazar; geçersiz satırlar 422 (Sahip, Satış)"
    )]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
    [ProducesResponseType<CustomerImportResultBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<CustomerImportResultBody>(
        StatusCodes.Status422UnprocessableEntity,
        "application/json"
    )]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<CustomerImportResultBody>> Import(
        IFormFile file,
        CancellationToken cancellationToken
    )
    {
        await using var stream = file.OpenReadStream();
        var result = await sender.Send(
            new ImportCustomersCommand(stream, file.Length),
            cancellationToken
        );
        var body = CustomerImportResultBody.From(result);
        return result.Imported ? Ok(body) : UnprocessableEntity(body);
    }
}
