using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Jobs;

/// <summary>
/// Kurum başına iş sayacı (BR-16; yılsız). <see cref="Last"/> verilen son sıradır; artırma veritabanında
/// atomik yapılır ve iş eklemesiyle aynı transaction'dadır (spec 0011, plan R6).
/// </summary>
public sealed class JobCounter : ITenantOwned
{
    private JobCounter() { }

    public Guid OrganizationId { get; private set; }

    public int Last { get; private set; }

    public static JobCounter Start(Guid organizationId)
    {
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("Kurum kimliği boş olamaz.", nameof(organizationId));
        }

        return new JobCounter { OrganizationId = organizationId, Last = 0 };
    }
}
