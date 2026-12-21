using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Persistence.Contexts;
using CompanyScorecard.Persistence.Interceptors;
using CompanyScorecard.Persistence.Repositories;
using CompanyScorecard.Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CompanyScorecard.Persistence;

public static class PersistenceServiceRegistration
{
    public const string ConnectionStringName = "Default";
    public const string PasswordKey = "Database:Password";

    public static IServiceCollection AddPersistenceServices(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        services.AddDbContext<ScorecardDbContext>(options =>
            Configure(options, BuildConnectionString(configuration))
        );
        services.AddScoped<IUserCredentialLookup, UserCredentialLookup>();
        services.AddScoped<IInvitationLookup, InvitationLookup>();
        services.AddScoped<IInvitationAcceptance, InvitationAcceptance>();
        services.AddScoped<IQuoteShareLinkLookup, QuoteShareLinkLookup>();
        services.AddScoped<ISharedQuoteReader, SharedQuoteReader>();
        services.AddScoped<ISharedQuoteDecisionWriter, SharedQuoteDecisionWriter>();
        services.AddScoped<IQuoteShareLinkRepository, QuoteShareLinkRepository>();
        services.AddScoped<IUserSessionLookup, UserSessionLookup>();
        services.AddScoped<IRefreshSessionLookup, RefreshSessionLookup>();
        services.AddScoped<IRefreshSessionStore, RefreshSessionStore>();
        services.AddScoped<IOrganizationRepository, OrganizationRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<IQuoteRepository, QuoteRepository>();
        services.AddScoped<IEventLog, EventLog>();
        services.AddScoped<IJobRepository, JobRepository>();
        services.AddScoped<IRevenueLineRepository, RevenueLineRepository>();
        services.AddScoped<ITargetRepository, TargetRepository>();
        services.AddScoped<IExpenseRepository, ExpenseRepository>();
        services.AddScoped<IScorecardReadModel, ScorecardReadModel>();
        services.AddScoped<IChainTransaction, ChainTransaction>();
        services.AddScoped<IAssigneeLookup, AssigneeLookup>();
        services.AddScoped<IOrganizationDirectory, OrganizationDirectory>();
        services.AddScoped<IWeeklySummaryStore, WeeklySummaryStore>();
        services.AddScoped<DevelopmentDataSeeder>();
        return services;
    }

    /// <summary>Olay kaydı koruyucusu her bağlamda (testlerin ve tohumlamanın kendi bağlamları dahil).</summary>
    internal static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(AppendOnlyGuard.Instance);

    /// <summary>
    /// Connection string parolasız da verilebilir; parola <c>Database:Password</c> ayarından
    /// (user-secrets / ortam değişkeni) eklenir. appsettings dosyalarında parola yoktur.
    /// </summary>
    private static string BuildConnectionString(IConfiguration configuration)
    {
        var raw = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException(
                $"ConnectionStrings:{ConnectionStringName} tanımlı değil."
            );
        var builder = new NpgsqlConnectionStringBuilder(raw);
        var password = configuration[PasswordKey];
        if (!string.IsNullOrEmpty(password))
        {
            builder.Password = password;
        }

        return builder.ConnectionString;
    }
}
