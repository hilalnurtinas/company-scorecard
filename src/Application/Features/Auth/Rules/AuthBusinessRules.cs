using System.Diagnostics.CodeAnalysis;
using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using NArchitecture.Core.Application.Rules;

namespace CompanyScorecard.Application.Features.Auth.Rules;

public sealed class AuthBusinessRules(IPasswordHashService passwordHashService) : BaseBusinessRules
{
    /// <summary>
    /// Kayıtlı olmayan e-posta ve hatalı parola aynı istisnayı üretir (AC-2); kullanıcı yoksa da bir
    /// özet doğrulaması yapılır.
    /// </summary>
    public UserCredential EnsureCredentialsAreValid(
        [NotNull] UserCredential? credential,
        string password
    )
    {
        var valid = passwordHashService.Verify(credential?.PasswordHash, password);
        // Erişimi kapalı kullanıcı yanlış parolayla aynı iletiyi alır (spec 0024 Req 7: hesap varlığı sızdırılmaz).
        if (!valid || credential is null || !credential.IsActive)
        {
            throw new InvalidCredentialsException();
        }

        return credential;
    }
}
