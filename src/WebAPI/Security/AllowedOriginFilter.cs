using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.WebAPI.Errors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;

namespace CompanyScorecard.WebAPI.Security;

/// <summary>
/// CSRF (spec 0039 Req 10, ADR-0014): yenileme ve çıkış yalnız uygulamanın kendi kökünden (<c>Origin</c> =
/// <see cref="AuthOptions.AllowedOrigin"/>) kabul edilir; <c>Origin</c> yoksa ya da uyuşmazsa 403. İzinli kök
/// tanımlı değilse (yalnız Development'ta mümkün) hiçbir istek kabul edilmez.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class AllowedOriginAttribute : Attribute, IResourceFilter
{
    public const string Title = "İstek uygulamanın kendi adresinden gelmiyor.";

    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var allowed = context
            .HttpContext.RequestServices.GetRequiredService<IOptions<AuthOptions>>()
            .Value.AllowedOrigin?.TrimEnd('/');
        var origin = context.HttpContext.Request.Headers.Origin.ToString();
        if (
            !string.IsNullOrEmpty(allowed)
            && context.HttpContext.Request.Headers.Origin.Count == 1
            && string.Equals(origin, allowed, StringComparison.OrdinalIgnoreCase)
        )
        {
            return;
        }

        context.Result = new ObjectResult(
            new ApiProblem
            {
                Type = "https://httpstatuses.io/403",
                Title = Title,
                Status = StatusCodes.Status403Forbidden,
                Code = ErrorCodes.OriginRejected,
                TraceId = context.HttpContext.TraceIdentifier,
            }
        )
        {
            StatusCode = StatusCodes.Status403Forbidden,
            ContentTypes = { ApiProblem.ContentType },
        };
    }

    public void OnResourceExecuted(ResourceExecutedContext context) { }
}
