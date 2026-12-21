using CompanyScorecard.Application.Common.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyScorecard.Infrastructure.Notifications;

/// <summary>
/// ADR-0012: kurum başına yeni DI kapsamı. Kapsam açılır açılmaz <see cref="SystemTenantContext"/> o kuruma bağlanır;
/// WebAPI'nin <see cref="ITenantContext"/> kaydı bağlı sistem kapsamını HTTP oturumuna tercih eder. HTTP isteği içinde
/// açılamaz: orada kurum yalnız JWT'den gelir (yasak 6).
/// </summary>
internal sealed class SystemTenantScope(
    IServiceScopeFactory scopeFactory,
    IHttpContextAccessor httpContextAccessor
) : ISystemTenantScope
{
    public async Task<T> RunAsync<T>(
        Guid organizationId,
        Func<IServiceProvider, CancellationToken, Task<T>> work,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(work);
        if (httpContextAccessor.HttpContext is not null)
        {
            throw new InvalidOperationException("Sistem kiracı kapsamı HTTP isteğinde açılamaz.");
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<SystemTenantContext>().Bind(organizationId);
        return await work(scope.ServiceProvider, cancellationToken);
    }
}

/// <summary>
/// Sistem kapsamının kiracı bağlamı: yalnız bağlandığı kurum, kullanıcı yok. Kapsam başına bir kez bağlanır; bağlanmamışsa
/// (HTTP isteği) hiçbir şey döndürmez ve WebAPI JWT bağlamını kullanır.
/// </summary>
public sealed class SystemTenantContext : ITenantContext
{
    public Guid? OrganizationId { get; private set; }

    public Guid? UserId => null;

    public bool IsBound => OrganizationId is not null;

    internal void Bind(Guid organizationId)
    {
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("Kurum kimliği boş olamaz.", nameof(organizationId));
        }

        if (IsBound)
        {
            throw new InvalidOperationException("Sistem kapsamı zaten bir kuruma bağlı.");
        }

        OrganizationId = organizationId;
    }
}
