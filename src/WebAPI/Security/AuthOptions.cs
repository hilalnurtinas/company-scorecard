using Microsoft.Extensions.Options;

namespace CompanyScorecard.WebAPI.Security;

/// <summary>
/// Oturum uçlarının ayarları (spec 0039 Req 10, ADR-0014). <see cref="AllowedOrigin"/> uygulamanın kendi kökü
/// (<c>Auth__AllowedOrigin</c>; geliştirmede <c>http://localhost:5173</c>): yenileme ve çıkış yalnız bu
/// <c>Origin</c>'den kabul edilir. Development dışında tanımlı değilse uygulama başlamaz.
/// </summary>
public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    public string? AllowedOrigin { get; set; }

    /// <summary>IP başına sabit pencere (yerleşik ASP.NET hız sınırlayıcı).</summary>
    public AuthRateLimitOptions RateLimit { get; set; } = new();
}

public sealed class AuthRateLimitOptions
{
    public int WindowSeconds { get; set; } = 60;

    public int LoginPermitLimit { get; set; } = 10;

    public int RefreshPermitLimit { get; set; } = 30;

    public int LogoutPermitLimit { get; set; } = 30;
}

/// <summary>
/// Başlangıç doğrulaması (G3): Development (ve yalnız testlerin kullandığı Testing) dışında izinli kök zorunlu; kök
/// yalnız şema + ana makine (+ port).
/// </summary>
public sealed class AuthOptionsValidator(IHostEnvironment environment)
    : IValidateOptions<AuthOptions>
{
    public const string TestingEnvironment = "Testing";

    public const string MissingOriginMessage =
        "Auth:AllowedOrigin tanımlı değil (Development dışında zorunlu; ör. Auth__AllowedOrigin=https://karne.example).";

    public ValidateOptionsResult Validate(string? name, AuthOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        if (string.IsNullOrWhiteSpace(options.AllowedOrigin))
        {
            // Test ortamı kendi kökünü verir (verilmezse yenileme/çıkış her isteği reddeder); WeeklySummary deseni.
            if (!environment.IsDevelopment() && !environment.IsEnvironment(TestingEnvironment))
            {
                failures.Add(MissingOriginMessage);
            }
        }
        else if (!IsOrigin(options.AllowedOrigin))
        {
            failures.Add(
                "Auth:AllowedOrigin yalnız şema, ana makine ve port olmalı (ör. https://karne.example)."
            );
        }

        var limits = options.RateLimit;
        if (
            limits.WindowSeconds < 1
            || limits.LoginPermitLimit < 1
            || limits.RefreshPermitLimit < 1
            || limits.LogoutPermitLimit < 1
        )
        {
            failures.Add("Auth:RateLimit değerleri 1 ya da daha büyük olmalı.");
        }

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsOrigin(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        && string.Equals(
            value.TrimEnd('/'),
            uri.GetLeftPart(UriPartial.Authority),
            StringComparison.OrdinalIgnoreCase
        );
}
