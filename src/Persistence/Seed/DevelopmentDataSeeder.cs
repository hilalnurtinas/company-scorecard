using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CompanyScorecard.Persistence.Seed;

/// <summary>
/// Geliştirme verisi: iki uydurma kurum, her birinde bir kullanıcı (spec 0004, Req 9). Parola repoda
/// değil, <c>Seed:Password</c> (user-secrets ya da ortam değişkeni) ayarından gelir; yoksa atlanır.
/// Var olan kullanıcı ADR-0006 aramasıyla (<see cref="IUserCredentialLookup"/>) tespit edilir.
/// </summary>
public sealed class DevelopmentDataSeeder(
    ScorecardDbContext dbContext,
    IUserCredentialLookup credentialLookup,
    IPasswordHashService passwordHashService,
    IConfiguration configuration,
    TimeProvider timeProvider,
    ILogger<DevelopmentDataSeeder> logger
)
{
    public const string PasswordKey = "Seed:Password";

    private static readonly (
        string Organization,
        string Email,
        string FullName,
        UserRole Role
    )[] Samples =
    [
        ("Boreas Mühendislik A.Ş.", "ayse.demir@boreas.example", "Ayşe Demir", UserRole.Owner),
        ("Vega Lojistik Ltd.", "mehmet.kaya@vega.example", "Mehmet Kaya", UserRole.Owner),
    ];

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var password = configuration[PasswordKey];
        if (string.IsNullOrWhiteSpace(password))
        {
            logger.LogInformation(
                "Geliştirme verisi atlandı: {Key} ayarı tanımlı değil.",
                PasswordKey
            );
            return;
        }

        var now = timeProvider.GetUtcNow();
        var added = 0;
        foreach (var sample in Samples)
        {
            var email = User.NormalizeEmail(sample.Email);
            if (await credentialLookup.FindByEmailAsync(email, cancellationToken) is not null)
            {
                continue;
            }

            var organization = Organization.Create(sample.Organization, now);
            dbContext.Organizations.Add(organization);
            dbContext.Users.Add(
                User.Create(
                    organization.Id,
                    email,
                    sample.FullName,
                    passwordHashService.Hash(password),
                    sample.Role,
                    now
                )
            );
            added++;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Geliştirme verisi: {Count} kurum eklendi.", added);
    }
}
