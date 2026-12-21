using CompanyScorecard.Application.Common.Documents;
using CompanyScorecard.Application.Common.Import;
using CompanyScorecard.Application.Common.Notifications;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Infrastructure.Documents;
using CompanyScorecard.Infrastructure.Import;
using CompanyScorecard.Infrastructure.Notifications;
using CompanyScorecard.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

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
        services.AddSingleton<IRefreshTokenFactory, RefreshTokenFactory>();
        services.AddSingleton<ISpreadsheetReader, OpenXmlSpreadsheetReader>();
        services.AddSingleton<ISpreadsheetWriter, OpenXmlSpreadsheetWriter>();
        services.AddSingleton<IQuoteDocumentRenderer, MigraDocQuoteDocumentRenderer>();

        // Haftalık özet (spec 0038; ADR-0012, ADR-0013): token anahtarı ve bağlantı kökü olmadan uygulama başlamaz.
        services
            .AddOptions<WeeklySummaryOptions>()
            .Bind(configuration.GetSection(WeeklySummaryOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services
            .AddOptions<SmtpOptions>()
            .Bind(configuration.GetSection(SmtpOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<SmtpOptions>, SmtpOptionsValidator>();
        services.AddSingleton(sp => new WeeklySummaryLinks(
            sp.GetRequiredService<IOptions<WeeklySummaryOptions>>().Value.AppBaseUrl
        ));
        services.AddSingleton<IUnsubscribeTokens, HmacUnsubscribeTokens>();
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddScoped<SystemTenantContext>();
        services.AddSingleton<ISystemTenantScope, SystemTenantScope>();
        return services;
    }
}
