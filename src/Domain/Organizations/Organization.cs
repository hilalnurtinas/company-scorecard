using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Organizations;

/// <summary>Kurum: kiracı; tüm verinin sahibi.</summary>
public sealed class Organization
{
    public const int NameMaxLength = 200;

    private Organization(Guid id, string name, DateTimeOffset createdAt)
    {
        Id = id;
        Name = name;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Kurumun saat dilimi (IANA). v1'de ayar ekranı yok; varsayılan <see cref="OrganizationClock.TimeZoneId"/>.
    /// Haftalık özetin pazartesi 08:00 penceresi ve haftası buna göredir (spec 0038 Req 1, ADR-0012).
    /// </summary>
    public string TimeZoneId { get; private set; } = OrganizationClock.TimeZoneId;

    /// <summary>
    /// Sahiplerin sürümü (spec 0024 Req 9): bir sahip düşürülünce ya da erişimi kapanınca artar. İki sahip birbirini
    /// aynı anda düşürürse ikinci kayıt bu satırın iyimser kilidine takılır; kurumda en az bir sahip kalır.
    /// </summary>
    public int OwnersVersion { get; private set; }

    /// <summary>İyimser kilit (xmin).</summary>
    public uint Version { get; private set; }

    /// <summary>Sahip kümesi değişti (düşürme ya da kapatma).</summary>
    public void TouchOwners() => OwnersVersion++;

    public static Organization Create(string name, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var trimmed = name.Trim();
        if (trimmed.Length > NameMaxLength)
        {
            throw new ArgumentException("Kurum adı çok uzun.", nameof(name));
        }

        return new Organization(Guid.CreateVersion7(now), trimmed, now);
    }
}
