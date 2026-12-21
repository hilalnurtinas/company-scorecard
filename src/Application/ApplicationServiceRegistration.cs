using CompanyScorecard.Application.Features.Auth.Rules;
using CompanyScorecard.Application.Features.Collections.Rules;
using CompanyScorecard.Application.Features.Customers.Rules;
using CompanyScorecard.Application.Features.Expenses.Rules;
using CompanyScorecard.Application.Features.Imports.Customers;
using CompanyScorecard.Application.Features.Imports.Expenses;
using CompanyScorecard.Application.Features.Imports.Quotes;
using CompanyScorecard.Application.Features.Jobs.Behaviors;
using CompanyScorecard.Application.Features.Jobs.Rules;
using CompanyScorecard.Application.Features.Notifications.Content;
using CompanyScorecard.Application.Features.Notifications.Rules;
using CompanyScorecard.Application.Features.Notifications.RunWeeklySummaries;
using CompanyScorecard.Application.Features.Organizations.Rules;
using CompanyScorecard.Application.Features.Quotes.Rules;
using CompanyScorecard.Application.Features.Quotes.ShareLinks;
using CompanyScorecard.Application.Features.Scorecard.Rules;
using CompanyScorecard.Application.Features.Targets.Rules;
using CompanyScorecard.Application.Features.Users.Rules;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Application.Pipelines.Validation;
using NArchitecture.Core.Mediator.DependencyInjection;

namespace CompanyScorecard.Application;

public static class ApplicationServiceRegistration
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        var assembly = typeof(ApplicationServiceRegistration).Assembly;

        // AddNArchitecturePipelines kullanılmaz: önbellek, loglama ve transaction hatları bu dilimde
        // gereksiz. Sıra: önce yetki (varsayılan reddet), sonra süresiz planın kayan ufku (spec 0033, ADR-0011:
        // yetkili oturumlu istekte handler'dan önce), sonra doğrulama.
        services.AddMediator(configuration =>
        {
            configuration.RegisterServicesFromAssembly(assembly);
            configuration.AddOpenBehavior(typeof(AuthorizationBehavior<,>));
            configuration.AddOpenBehavior(typeof(OpenEndedHorizonBehavior<,>));
            configuration.AddOpenBehavior(typeof(RequestValidationBehavior<,>));
        });
        services.AddScoped<OpenEndedHorizonScope>();
        services.AddValidatorsFromAssembly(assembly);
        services.AddScoped<AuthBusinessRules>();
        services.AddScoped<UserBusinessRules>();
        services.AddScoped<OrganizationBusinessRules>();
        services.AddScoped<CustomerBusinessRules>();
        services.AddScoped<QuoteBusinessRules>();
        services.AddScoped<JobBusinessRules>();
        services.AddScoped<CollectionBusinessRules>();
        services.AddScoped<TargetBusinessRules>();
        services.AddScoped<ExpenseBusinessRules>();
        services.AddScoped<ScorecardBusinessRules>();
        services.AddScoped<CustomerImportValidation>();
        services.AddScoped<QuoteImportValidation>();
        services.AddScoped<ExpenseImportValidation>();
        services.AddScoped<SharedQuoteResolver>();
        services.AddScoped<NotificationBusinessRules>();
        services.AddScoped<WeeklySummaryComposer>();
        services.AddScoped<WeeklySummaryOrganizationRun>();
        return services;
    }
}
