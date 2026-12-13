using CompanyScorecard.Domain.Users;

namespace CompanyScorecard.Application.Common.Persistence;

/// <summary>
/// Teklif sorumlusu adayları (spec 0006, Req 1): kiracı filtresine tabi kullanıcı okuması. Yalnız
/// kimlik, ad ve rol döner; e-posta dönmez (KVKK).
/// </summary>
public interface IAssigneeLookup
{
    /// <summary>Kurumun kullanıcısı (rolü ne olursa olsun); başka kurumun kullanıcısı <c>null</c>.</summary>
    Task<AssigneeCandidate?> FindAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Sorumlu olabilecek (Sahip, Satış; erişimi açık) kullanıcılar; ada göre Türkçe alfabe sırası.</summary>
    Task<IReadOnlyList<AssigneeCandidate>> ListEligibleAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Sorumlu olabilecek (Sahip, Satış) kullanıcıların normalleşmiş e-postası → kimlik ve ad (spec 0022 Req 4). Yalnız
    /// eşleme içindir; e-postalar yanıta ve loglara yazılmaz (KVKK).
    /// </summary>
    Task<IReadOnlyDictionary<string, AssigneeCandidate>> ListEligibleByEmailAsync(
        CancellationToken cancellationToken
    );
}

public sealed record AssigneeCandidate(
    Guid Id,
    string FullName,
    UserRole Role,
    bool IsActive = true
)
{
    /// <summary>Sorumlu olabilecek roller: Sahip ve Satış.</summary>
    public static readonly IReadOnlyList<UserRole> EligibleRoles = [UserRole.Owner, UserRole.Sales];

    /// <summary>Yeni atamada: rolü uygun ve erişimi açık (spec 0024 Req 7).</summary>
    public bool IsEligible => IsActive && EligibleRoles.Contains(Role);
}
