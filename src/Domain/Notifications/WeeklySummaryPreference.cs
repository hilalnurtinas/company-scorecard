using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Users;

namespace CompanyScorecard.Domain.Notifications;

/// <summary>
/// Kullanıcının haftalık özet tercihi (spec 0038 Req 2, 10, 11): kullanıcının açıkça seçtiği açık/kapalı. Satır yoksa
/// rol varsayılanı geçerlidir (<see cref="DefaultFor"/>: Sahip açık, diğer roller kapalı); rol değişikliği açıkça
/// seçilmiş tercihi değiştirmez. Adres, ad ya da içerik tutmaz. Olay kaydına yazılmaz (Req 12).
/// </summary>
public sealed class WeeklySummaryPreference : ITenantOwned
{
    private WeeklySummaryPreference() { }

    public Guid OrganizationId { get; private set; }

    public Guid UserId { get; private set; }

    public bool Enabled { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Rol varsayılanı: tercih hiç seçilmediyse yalnız Sahip'te açık.</summary>
    public static bool DefaultFor(UserRole role) => role == UserRole.Owner;

    /// <summary>Etkin tercih: açıkça seçilmişse o, değilse rol varsayılanı.</summary>
    public static bool IsEnabled(bool? explicitChoice, UserRole role) =>
        explicitChoice ?? DefaultFor(role);

    public static WeeklySummaryPreference Create(
        Guid organizationId,
        Guid userId,
        bool enabled,
        DateTimeOffset now
    )
    {
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("Kurum kimliği boş olamaz.", nameof(organizationId));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        return new WeeklySummaryPreference
        {
            OrganizationId = organizationId,
            UserId = userId,
            Enabled = enabled,
            UpdatedAt = now,
        };
    }

    public void Set(bool enabled, DateTimeOffset now)
    {
        Enabled = enabled;
        UpdatedAt = now;
    }
}
