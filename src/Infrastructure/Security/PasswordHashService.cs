using CompanyScorecard.Application.Common.Security;
using Microsoft.AspNetCore.Identity;

namespace CompanyScorecard.Infrastructure.Security;

/// <summary>ASP.NET Core Identity <see cref="PasswordHasher{TUser}"/>: PBKDF2 (V3, HMAC-SHA512) — ADR-0001.</summary>
public sealed class PasswordHashService : IPasswordHashService
{
    private static readonly PasswordHasher<object> Hasher = new();
    private static readonly object Subject = new();

    // Başlangıçta üretilir: ilk "kullanıcı yok" isteği ekstra hash maliyeti taşımaz (zamanlama farkı yok).
    private static readonly string DummyHash = Hasher.HashPassword(
        Subject,
        Guid.NewGuid().ToString("N")
    );

    public string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        return Hasher.HashPassword(Subject, password);
    }

    public bool Verify(string? passwordHash, string password)
    {
        if (string.IsNullOrEmpty(passwordHash))
        {
            // Kullanıcı yokken de aynı maliyette bir doğrulama yapılır; sonuç her zaman false.
            Hasher.VerifyHashedPassword(Subject, DummyHash, password ?? string.Empty);
            return false;
        }

        if (string.IsNullOrEmpty(password))
        {
            return false;
        }

        try
        {
            return Hasher.VerifyHashedPassword(Subject, passwordHash, password)
                is PasswordVerificationResult.Success
                    or PasswordVerificationResult.SuccessRehashNeeded;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
