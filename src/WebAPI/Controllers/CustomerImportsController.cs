using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Import;
using CompanyScorecard.Application.Features.Imports.Customers;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
using CompanyScorecard.WebAPI.Import;
using CompanyScorecard.WebAPI.OpenApi;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Controllers;

/// <summary>
/// Excel'den müşteri aktarımı (spec 0021; hassas alan 5). Sahip ve Satış (komutların rol listesi). Gövde form
/// bağlamasıyla değil <see cref="MultipartReader"/> ile, yetki denetiminden sonra ve yalnız bellekte okunur:
/// dosya diske (geçici dosyaya da) yazılmaz, 5 MB'ı aşan dosya "Dosya 5 MB'tan büyük." ile reddedilir (review 1
/// M-2, M-3). Hücre içeriği ve dosya adı loglanmaz (KVKK).
/// </summary>
[ApiController]
[Authorize]
[Route("api/customer-imports")]
public sealed class CustomerImportsController(ISender sender) : ControllerBase
{
    /// <summary>Gövde sınırı: 5 MB dosya + çok parçalı biçim payı.</summary>
    private const long MaxRequestBytes = 6L * 1024 * 1024;
    private const string FilePartName = "file";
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
    [SingleFileUpload]
    [DisableFormValueModelBinding]
    [RequestSizeLimit(MaxRequestBytes)]
    [ProducesResponseType<CustomerImportPreviewBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    public async Task<ActionResult<CustomerImportPreviewBody>> Preview()
    {
        // Parametre yok: model bağlama form okuyucuyu çalıştırıp gövdeyi diske tamponlardı (review 1 M-3).
        var cancellationToken = HttpContext.RequestAborted;
        var result = await sender.Send(
            new PreviewCustomerImportCommand(ReadUploadAsync),
            cancellationToken
        );
        return Ok(CustomerImportPreviewBody.From(result));
    }

    [HttpPost]
    [EndpointName("importCustomers")]
    [EndpointSummary(
        "Müşterileri aktarır: yeniden doğrular, hep-ya-hiç yazar; geçersiz satırlar 422 (Sahip, Satış)"
    )]
    [SingleFileUpload]
    [DisableFormValueModelBinding]
    [RequestSizeLimit(MaxRequestBytes)]
    [ProducesResponseType<CustomerImportResultBody>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<CustomerImportResultBody>(
        StatusCodes.Status422UnprocessableEntity,
        "application/json"
    )]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status400BadRequest, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status401Unauthorized, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status403Forbidden, ApiProblem.ContentType)]
    [ProducesResponseType<ApiProblem>(StatusCodes.Status409Conflict, ApiProblem.ContentType)]
    public async Task<ActionResult<CustomerImportResultBody>> Import()
    {
        var cancellationToken = HttpContext.RequestAborted;
        var result = await sender.Send(
            new ImportCustomersCommand(ReadUploadAsync),
            cancellationToken
        );
        var body = CustomerImportResultBody.From(result);
        return result.Imported ? Ok(body) : UnprocessableEntity(body);
    }

    private Task<ImportUpload> ReadUploadAsync(CancellationToken cancellationToken) =>
        MultipartUpload.ReadAsync(Request, cancellationToken);
}
