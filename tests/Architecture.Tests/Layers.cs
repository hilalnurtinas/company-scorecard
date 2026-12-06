using System.Reflection;
using CompanyScorecard.Application;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.Infrastructure;
using CompanyScorecard.Persistence;
using CompanyScorecard.WebAPI.Controllers;

namespace CompanyScorecard.Architecture.Tests;

internal static class Layers
{
    public static readonly Assembly Domain = typeof(User).Assembly;
    public static readonly Assembly Application = typeof(ApplicationServiceRegistration).Assembly;
    public static readonly Assembly Persistence = typeof(PersistenceServiceRegistration).Assembly;
    public static readonly Assembly Infrastructure =
        typeof(InfrastructureServiceRegistration).Assembly;
    public static readonly Assembly WebApi = typeof(AuthController).Assembly;
}
