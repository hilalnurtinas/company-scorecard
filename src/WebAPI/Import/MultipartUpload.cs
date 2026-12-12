using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Import;
using CompanyScorecard.Application.Features.Imports.Customers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace CompanyScorecard.WebAPI.Import;

/// <summary>
/// Tek dosyalı çok parçalı yükleme (spec 0021 review 1 M-2, M-3; spec 0022 ortak kullanım): <c>file</c> parçası form
/// bağlamasız, yalnız bellekte ve en çok 5 MB okunur; dosya diske yazılmaz. Gövde çok parçalı değilse, dosya parçası
/// yoksa ya da biçim bozuksa "Dosya okunamadı", sınır aşılırsa "Dosya 5 MB'tan büyük.".
/// </summary>
internal static class MultipartUpload
{
    private const string FilePartName = "file";

    public static async Task<ImportUpload> ReadAsync(
        HttpRequest request,
        CancellationToken cancellationToken
    )
    {
        if (
            !MediaTypeHeaderValue.TryParse(request.ContentType, out var mediaType)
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

        var reader = new MultipartReader(boundary, request.Body);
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
}

/// <summary>
/// Form değer sağlayıcılarını kaldırır: MVC gövdeyi form olarak okumaz (ve diske tamponlamaz); gövde yalnız
/// <see cref="MultipartUpload"/> ile okunur. Eylem parametresiz olmalıdır (spec 0021 review 1 M-3; Known traps).
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class DisableFormValueModelBindingAttribute : Attribute, IResourceFilter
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
