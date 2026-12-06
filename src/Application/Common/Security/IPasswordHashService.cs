namespace CompanyScorecard.Application.Common.Security;

/// <summary>Parola özeti (PBKDF2, ADR-0001).</summary>
public interface IPasswordHashService
{
    string Hash(string password);

    /// <summary>
    /// Parolayı özetle karşılaştırır. <paramref name="passwordHash"/> <c>null</c> ise (kullanıcı yok)
    /// yine bir özet hesaplanır ve <c>false</c> döner; iki durum aynı yoldan geçer.
    /// </summary>
    bool Verify(string? passwordHash, string password);
}
