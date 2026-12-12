using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Import;
using CompanyScorecard.Application.Features.Imports.Customers;
using CompanyScorecard.WebAPI.Contracts;
using CompanyScorecard.WebAPI.Errors;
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

    /// <summary>
    /// <c>file</c> parçasını belleğe okur (en çok 5 MB). Gövde çok parçalı değilse, dosya parçası yoksa ya da biçim
    /// bozuksa "Dosya okunamadı"; sınır aşılırsa "Dosya 5 MB'tan büyük."
    /// </summary>
    private async Task<ImportUpload> ReadUploadAsync(CancellationToken cancellationToken)
    {
        if (
            !MediaTypeHeaderValue.TryParse(Request.ContentType, out var mediaType)
            || !mediaType.MediaType.Equals(
                "multipart/form-data",
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new ImportFileRejectedException(CustomerImportValidation.UnreadableMessage);
        }

        var boundary = HeaderUtilities.RemoveQuotes(mediaType.Boundary).Value;
        if (string.IsNullOrEmpty(boundary))
        {
            throw new ImportFileRejectedException(CustomerImportValidation.UnreadableMessage);
        }

        var reader = new MultipartReader(boundary, Request.Body);
        try
        {
            while (await reader.ReadNextSectionAsync(cancellationToken) is { } section)
            {
                if (
                    !ContentDispositionHeaderValue.TryParse(
                        section.ContentDisposition,
                        out var disposition
                    )
                    || !disposition.IsFileDisposition()
                    || HeaderUtilities.RemoveQuotes(disposition.Name).Value != FilePartName
                )
                {
                    continue;
                }

                var file = await CopyLimitedAsync(section.Body, cancellationToken);
                return new ImportUpload(file, file.Length);
            }
        }
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            throw new ImportFileRejectedException(
                e is BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge }
                    ? CustomerImportValidation.TooLargeMessage
                    : CustomerImportValidation.UnreadableMessage
            );
        }

        throw new ImportFileRejectedException(CustomerImportValidation.UnreadableMessage);
    }

    private static async Task<MemoryStream> CopyLimitedAsync(
        Stream source,
        CancellationToken cancellationToken
    )
    {
        var buffer = new MemoryStream();
        var chunk = new byte[81_920];
        int read;
        while ((read = await source.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > CustomerImportValidation.MaxFileBytes)
            {
                await buffer.DisposeAsync();
                throw new ImportFileRejectedException(CustomerImportValidation.TooLargeMessage);
            }

            buffer.Write(chunk, 0, read);
        }

        buffer.Position = 0;
        return buffer;
    }

    /// <summary>
    /// Form değer sağlayıcılarını kaldırır: MVC gövdeyi form olarak okumaz (ve diske tamponlamaz); gövde yalnız
    /// <see cref="MultipartReader"/> ile okunur.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    private sealed class DisableFormValueModelBindingAttribute : Attribute, IResourceFilter
    {
        public void OnResourceExecuting(ResourceExecutingContext context)
        {
            var factories = context.ValueProviderFactories;
            factories.RemoveType<FormValueProviderFactory>();
            factories.RemoveType<FormFileValueProviderFactory>();
            factories.RemoveType<JQueryFormValueProviderFactory>();
        }

        public void OnResourceExecuted(ResourceExecutedContext context) { }
    }
}
