using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CompanyScorecard.WebAPI.OpenApi;

/// <summary>
/// Gövdesi elle okunan tek dosyalı çok parçalı uçlar (spec 0021, review 1 M-3): form bağlama kullanılmadığı için
/// istek gövdesi belgeye bu işaretle eklenir — <c>multipart/form-data</c>, <c>file</c> (ikili).
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class SingleFileUploadAttribute : Attribute
{
    /// <summary>
    /// Eylem parametresiz olduğundan (form bağlaması yok) elle okunan isteğe bağlı mantıksal sorgu bayrağı; belgeye
    /// sorgu parametresi olarak eklenir (spec 0022: <c>confirmDuplicates</c>).
    /// </summary>
    public string? BooleanQuery { get; init; }
}

internal sealed class FileUploadOperationTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        var upload = context
            .Description.ActionDescriptor.EndpointMetadata.OfType<SingleFileUploadAttribute>()
            .FirstOrDefault();
        if (upload is null)
        {
            return Task.CompletedTask;
        }

        if (upload.BooleanQuery is { } query)
        {
            operation.Parameters ??= [];
            operation.Parameters.Add(
                new OpenApiParameter
                {
                    Name = query,
                    In = ParameterLocation.Query,
                    Required = false,
                    Schema = new OpenApiSchema { Type = JsonSchemaType.Boolean },
                }
            );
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
