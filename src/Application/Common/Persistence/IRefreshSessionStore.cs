using CompanyScorecard.Domain.Users;

namespace CompanyScorecard.Application.Common.Persistence;

/// <summary>
/// ADR-0014: yenileme isteğinde oturum (JWT) yoktur; zincir yalnız token özetiyle, kiracı filtresinin BEŞİNCİ dar
/// istisnasıyla bulunur. Yalnız zincir kimliği ve kurumu döner; sonraki bütün okuma ve yazmalar o kurumun filtresi
/// altındadır (<see cref="IRefreshSessionStore"/>).
/// </summary>
public interface IRefreshSessionLookup
{
    /// <summary>Özet zincirin güncel ya da bir önceki token'ıysa zincir; değilse <c>null</c>.</summary>
    Task<RefreshSessionKey?> FindByTokenHashAsync(
        string tokenHash,
        CancellationToken cancellationToken
    );
}

public sealed record RefreshSessionKey(Guid ChainId, Guid OrganizationId);

/// <summary>
/// Oturum zincirlerinin yazımı (spec 0039). Oturumsuz uçlar (giriş, yenileme, çıkış) kurumu kayıttan bilir; yazım o
/// kuruma bağlı ayrı bir bağlamla, kiracı filtresi altında yapılır (ADR-0008/0010 deseni).
/// </summary>
public interface IRefreshSessionStore
{
    /// <summary>Girişte yeni zincir (zincirin kurumuna bağlı bağlamla).</summary>
    Task AddAsync(RefreshSession session, CancellationToken cancellationToken);

    /// <summary>Verilen kuruma bağlı yeni bir bağlam açar.</summary>
    IRefreshSessionScope Open(Guid organizationId);
}

/// <summary>Tek kuruma bağlı bağlam: okuma ve yazmalar yalnız o kurumun satırlarını görür.</summary>
public interface IRefreshSessionScope : IAsyncDisposable
{
    /// <summary>Zincir (izlenir).</summary>
    Task<RefreshSession?> FindAsync(Guid chainId, CancellationToken cancellationToken);

    /// <summary>Kullanıcının güncel rolü, erişimi ve oturum sürümü (parola özeti boş döner).</summary>
    Task<UserCredential?> FindUserAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Kaydeder; zincir okunduktan sonra başka bir istekte değiştiyse (iyimser kilit) <c>false</c>.</summary>
    Task<bool> TrySaveAsync(CancellationToken cancellationToken);
}
