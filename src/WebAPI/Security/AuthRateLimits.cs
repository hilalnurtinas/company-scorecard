using System.Globalization;
using System.Threading.RateLimiting;
using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.WebAPI.Errors;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace CompanyScorecard.WebAPI.Security;

/// <summary>
/// Giriş, yenileme ve çıkış uçlarının hız sınırı (spec 0039 Req 10, plan R3): yerleşik ASP.NET hız sınırlayıcı, IP
/// başına sabit pencere, kuyruk yok; aşılınca 429 <c>ProblemDetails</c>. Sınırlar <see cref="AuthOptions.RateLimit"/>.
/// </summary>
public static class AuthRateLimits
{
    public const string Login = "auth-login";
    public const string Refresh = "auth-refresh";
    public const string Logout = "auth-logout";
    public const string Title = "Çok fazla deneme yapıldı. Biraz bekleyip yeniden deneyin.";

    public static IServiceCollection AddAuthRateLimits(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(Login, context => Partition(context, Login, l => l.LoginPermitLimit));
            options.AddPolicy(Refresh, context =>
                Partition(context, Refresh, l => l.RefreshPermitLimit)
            );
            options.AddPolicy(Logout, context =>
                Partition(context, Logout, l => l.LogoutPermitLimit)
            );
            options.OnRejected = async (context, cancellationToken) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter = (
                        (int)Math.Ceiling(retryAfter.TotalSeconds)
                    ).ToString(CultureInfo.InvariantCulture);
                }

                await ApiProblemWriter.WriteAsync(
                    context.HttpContext,
                    StatusCodes.Status429TooManyRequests,
                    ErrorCodes.RateLimited,
                    Title
                );
            };
        });

    private static RateLimitPartition<string> Partition(
        HttpContext context,
        string policy,
        Func<AuthRateLimitOptions, int> permitLimit
    )
    {
        var limits = context
            .RequestServices.GetRequiredService<IOptions<AuthOptions>>()
            .Value.RateLimit;
        var address = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(
            $"{policy}:{address}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit(limits),
                Window = TimeSpan.FromSeconds(limits.WindowSeconds),
                QueueLimit = 0,
                AutoReplenishment = true,
            }
        );
    }
}
