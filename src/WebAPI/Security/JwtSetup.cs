using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Infrastructure.Security;
using CompanyScorecard.WebAPI.Errors;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace CompanyScorecard.WebAPI.Security;

public static class JwtSetup
{
    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services
            .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>, TimeProvider>(
                (options, jwtOptions, timeProvider) =>
                {
                    var settings = jwtOptions.Value;
                    // "role" → ClaimTypes.Role: NArchitecture AuthorizationBehavior rolleri bu tipten okur.
                    options.MapInboundClaims = true;
                    options.TimeProvider = timeProvider;
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidIssuer = settings.Issuer,
                        ValidateAudience = true,
                        ValidAudience = settings.Audience,
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = JwtAccessTokenService.CreateSigningKey(
                            settings.SigningKey
                        ),
                        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                        RequireExpirationTime = true,
                        ValidateLifetime = true,
                        ClockSkew = TimeSpan.Zero,
                        // Süre denetimi enjekte edilen saatle (FakeTimeProvider testlerde süreyi sürer).
                        LifetimeValidator = (notBefore, expires, _, _) =>
                        {
                            var now = timeProvider.GetUtcNow().UtcDateTime;
                            return expires is { } exp
                                && now < exp
                                && (notBefore is not { } nbf || nbf <= now);
                        },
                    };
                    options.Events = new JwtBearerEvents
                    {
                        // Spec 0024 Req 8: token'ın oturum sürümü kullanıcının güncel sürümü değilse ya da erişim
                        // kapalıysa kimlik reddedilir. Sorgu kiracı filtresi altında: kurum doğrulanmış token'dan.
                        OnTokenValidated = SessionVersionCheck.ValidateAsync,
                        OnChallenge = async context =>
                        {
                            context.HandleResponse();
                            var expired = context.HttpContext.Items.ContainsKey(
                                SessionVersionCheck.ExpiredItem
                            );
                            await ApiProblemWriter.WriteAsync(
                                context.HttpContext,
                                StatusCodes.Status401Unauthorized,
                                expired ? ErrorCodes.SessionExpired : ErrorCodes.Unauthenticated,
                                expired
                                    ? ProblemTitles.SessionExpired
                                    : ProblemTitles.Unauthenticated
                            );
                        },
                        OnForbidden = context =>
                            ApiProblemWriter.WriteAsync(
                                context.HttpContext,
                                StatusCodes.Status403Forbidden,
                                ErrorCodes.Forbidden,
                                ProblemTitles.Forbidden
                            ),
                    };
                }
            );
        return services;
    }
}
