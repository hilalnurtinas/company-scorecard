using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Common.Errors;

/// <summary>
/// Doğrulanmış token'da oturum claim'leri (<c>org_id</c>, <c>sub</c>) yok ya da geçersiz: oturum yok
/// sayılır → 401 <c>auth.unauthenticated</c> (403 değil; yetki değil kimlik sorunu).
/// </summary>
public sealed class UnauthenticatedException : AuthorizationException
{
    public UnauthenticatedException()
        : base("Oturum bulunamadı.") { }
}
