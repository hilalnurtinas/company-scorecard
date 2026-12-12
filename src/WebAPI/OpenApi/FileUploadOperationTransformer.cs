using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CompanyScorecard.WebAPI.OpenApi;

/// <summary>
/// Gövdesi elle okunan tek dosyalı çok parçalı uçlar (spec 0021, review 1 M-3): form bağlama kullanılmadığı için
/// istek gövdesi belgeye bu işaretle eklenir — <c>multipart/form-data</c>, <c>file</c> (ikili).
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class SingleFileUploadAttribute : Attribute;

internal sealed class FileUploadOperationTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        if (
            !context
                .Description.ActionDescriptor.EndpointMetadata.OfType<SingleFileUploadAttribute>()
                .Any()
        )
        {
            return Task.CompletedTask;
        }

        operation.RequestBody = new OpenApiRequestBody
        {
            Required = true,
            Content = new Dictionary<string, OpenApiMediaType>
            {
                ["multipart/form-data"] = new OpenApiMediaType
                {
                    Schema = new OpenApiSchema
                    {
                        Type = JsonSchemaType.Object,
                        Properties = new Dictionary<string, IOpenApiSchema>
                        {
                            ["file"] = new OpenApiSchema
                            {
                                Type = JsonSchemaType.String,
                                Format = "binary",
                            },
                        },
                    },
                },
            },
        };
        return Task.CompletedTask;
    }
}
