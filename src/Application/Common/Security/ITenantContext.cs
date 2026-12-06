namespace CompanyScorecard.Application.Common.Security;

/// <summary>
/// Oturumdaki kiracı bağlamı. Değerler yalnız doğrulanmış oturumdan (JWT claim) gelir; istekten
/// (sorgu, başlık, gövde) asla okunmaz. Oturum yoksa ikisi de <c>null</c>'dır.
/// </summary>
public interface ITenantContext
{
    Guid? OrganizationId { get; }

    Guid? UserId { get; }
}
