namespace CompanyScorecard.Application.Common.Persistence;

/// <summary>
/// ADR-0012: kiracı filtresinin DÖRDÜNCÜ dar istisnası. Zamanlanmış sistem eyleminin oturumu yoktur; hangi kurumların
/// var olduğunu yalnız bu okuma söyler. Yalnız kurum kimliği ve saat dilimi döner — ad, kullanıcı ya da iş verisi yok.
/// Her kurumun verisi ardından o kuruma bağlı sistem kapsamında (<c>ISystemTenantScope</c>), kiracı filtresi altında
/// okunur.
/// </summary>
public interface IOrganizationDirectory
{
    Task<IReadOnlyList<OrganizationSchedule>> ListAsync(CancellationToken cancellationToken);
}

/// <summary>Kurum kimliği ve saat dilimi (IANA).</summary>
public sealed record OrganizationSchedule(Guid OrganizationId, string TimeZoneId);
