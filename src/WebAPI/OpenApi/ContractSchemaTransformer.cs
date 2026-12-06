using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace CompanyScorecard.WebAPI.OpenApi;

/// <summary>
/// Üretilen şemayı sözleşmeyle hizalar: dize enum'lara <c>type: string</c>, <c>[EmailAddress]</c>
/// alanlarına <c>format: email</c>.
/// </summary>
internal sealed class ContractSchemaTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        if (context.JsonTypeInfo.Type.IsEnum && schema.Enum is { Count: > 0 })
        {
            schema.Type = JsonSchemaType.String;
        }

        var attributes = context.JsonPropertyInfo?.AttributeProvider?.GetCustomAttributes(
            typeof(EmailAddressAttribute),
            inherit: true
        );
        if (attributes is { Length: > 0 })
        {
            schema.Format = "email";
        }

        return Task.CompletedTask;
    }
}
