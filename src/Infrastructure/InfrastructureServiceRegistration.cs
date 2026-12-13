using CompanyScorecard.Application.Common.Documents;
using CompanyScorecard.Application.Common.Import;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Infrastructure.Documents;
using CompanyScorecard.Infrastructure.Import;
using CompanyScorecard.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CompanyScorecard.Infrastructure;

public static class InfrastructureServiceRegistration
{
    public static IServiceCollection AddInfrastructureServices(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        services
            .AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IPasswordHashService, PasswordHashService>();
        services.AddSingleton<IAccessTokenService, JwtAccessTokenService>();
        services.AddSingleton<ISpreadsheetReader, OpenXmlSpreadsheetReader>();
        services.AddSingleton<ISpreadsheetWriter, OpenXmlSpreadsheetWriter>();
        services.AddSingleton<IQuoteDocumentRenderer, MigraDocQuoteDocumentRenderer>();
        return services;
    }
}
