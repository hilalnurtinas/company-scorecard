using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;

namespace CompanyScorecard.WebAPI.Errors;

public static class ApiProblemWriter
{
    public static async Task WriteAsync(
        HttpContext context,
        int status,
        string code,
        string title,
        IDictionary<string, string[]>? errors = null,
        Guid? existingCustomerId = null,
        string? existingTitle = null
    )
    {
        var problem = new ApiProblem
        {
            Type = $"https://httpstatuses.io/{status}",
            Title = title,
            Status = status,
            Code = code,
            TraceId = Activity.Current?.Id ?? context.TraceIdentifier,
            Errors = errors,
            ExistingCustomerId = existingCustomerId,
            ExistingTitle = existingTitle,
        };
        var jsonOptions = context.RequestServices.GetRequiredService<IOptions<JsonOptions>>().Value;
        context.Response.StatusCode = status;
        context.Response.ContentType = ApiProblem.ContentType;
        await JsonSerializer.SerializeAsync(
            context.Response.Body,
            problem,
            jsonOptions.SerializerOptions,
            context.RequestAborted
        );
    }
}
