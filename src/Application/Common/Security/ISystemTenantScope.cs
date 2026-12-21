namespace CompanyScorecard.Application.Common.Security;

/// <summary>
/// ADR-0012: oturumsuz sistem eylemi için kurum başına yeni bir DI kapsamı. Kapsamın içinde <see cref="ITenantContext"/>
/// yalnız verilen kurumu döndürür (kullanıcısız); bütün okuma ve yazmalar normal kiracı filtresi altındadır. HTTP isteği
/// içinde açılamaz (orada kiracı yalnız JWT'den gelir).
/// </summary>
public interface ISystemTenantScope
{
    Task<T> RunAsync<T>(
        Guid organizationId,
        Func<IServiceProvider, CancellationToken, Task<T>> work,
        CancellationToken cancellationToken
    );
}
