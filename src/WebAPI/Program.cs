using System.Text.Json;
using System.Text.Json.Serialization;
using CompanyScorecard.Application;
using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Infrastructure;
using CompanyScorecard.Persistence;
using CompanyScorecard.Persistence.Contexts;
using CompanyScorecard.Persistence.Seed;
using CompanyScorecard.WebAPI.Errors;
using CompanyScorecard.WebAPI.OpenApi;
using CompanyScorecard.WebAPI.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantContext, HttpTenantContext>();
builder.Services.AddApplicationServices();
builder.Services.AddPersistenceServices(builder.Configuration);
builder.Services.AddInfrastructureServices(builder.Configuration);
builder.Services.AddJwtAuthentication();
builder.Services.AddAuthorization();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddProblemDetails();

// NumberHandling.Strict: sayılar dize olarak kabul edilmez (OpenAPI'de "integer" kalır).
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    o.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
});
builder
    .Services.AddControllers()
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        o.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        o.JsonSerializerOptions.NumberHandling = JsonNumberHandling.Strict;
    })
    .ConfigureApiBehaviorOptions(o =>
        o.InvalidModelStateResponseFactory = context =>
        {
            var errors = context
                .ModelState.Where(e => e.Value is { Errors.Count: > 0 })
                .ToDictionary(
                    e => JsonNamingPolicy.CamelCase.ConvertName(e.Key),
                    e => e.Value!.Errors.Select(_ => "Geçersiz değer.").ToArray(),
                    StringComparer.Ordinal
                );
            return new ObjectResult(
                new ApiProblem
                {
                    Type = "https://httpstatuses.io/400",
                    Title = ProblemTitles.ValidationFailed,
                    Status = StatusCodes.Status400BadRequest,
                    Code = ErrorCodes.ValidationFailed,
                    TraceId = context.HttpContext.TraceIdentifier,
                    Errors = errors,
                }
            )
            {
                StatusCode = StatusCodes.Status400BadRequest,
                ContentTypes = { ApiProblem.ContentType },
            };
        }
    );
builder.Services.AddOpenApi(o =>
{
    o.AddDocumentTransformer<ContractDocumentTransformer>();
    o.AddOperationTransformer<BearerOperationTransformer>();
    o.AddOperationTransformer<FileUploadOperationTransformer>();
    o.AddSchemaTransformer<ContractSchemaTransformer>();
});

var app = builder.Build();

app.UseExceptionHandler();
if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing"))
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testing"))
{
    app.MapOpenApi();
}

if (app.Environment.IsDevelopment())
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<ScorecardDbContext>().Database.MigrateAsync();
    await scope
        .ServiceProvider.GetRequiredService<DevelopmentDataSeeder>()
        .SeedAsync(CancellationToken.None);
}

await app.RunAsync();

/// <summary>WebApplicationFactory için.</summary>
public partial class Program;
