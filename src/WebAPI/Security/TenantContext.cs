using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Infrastructure.Notifications;

namespace CompanyScorecard.WebAPI.Security;

/// <summary>
/// Kapsamın kiracı bağlamı (ADR-0012): sistem kapsamı bir kuruma bağlıysa (zamanlanmış haftalık özet) o kurum,
/// kullanıcısız; değilse doğrulanmış JWT (<see cref="HttpTenantContext"/>). Sistem kapsamı HTTP isteğinde açılamaz;
/// HTTP isteğinde değerler her zaman yalnız token'dan gelir (yasak 6).
/// </summary>
public sealed class TenantContext(SystemTenantContext system, HttpTenantContext http)
    : ITenantContext
{
    public Guid? OrganizationId => system.IsBound ? system.OrganizationId : http.OrganizationId;

    public Guid? UserId => system.IsBound ? null : http.UserId;
}
