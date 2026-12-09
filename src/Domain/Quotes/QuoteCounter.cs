using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Quotes;

/// <summary>
/// Kurum ve yıl başına teklif sayacı (BR-16). <see cref="Last"/> o yıl verilen son sıradır; artırma
/// veritabanında atomik yapılır ve teklif eklemesiyle aynı transaction'dadır (spec 0006, plan R1).
/// </summary>
public sealed class QuoteCounter : ITenantOwned
{
    private QuoteCounter() { }

    public Guid OrganizationId { get; private set; }

    public int Year { get; private set; }

    public int Last { get; private set; }

    public static QuoteCounter Start(Guid organizationId, int year)
    {
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("Kurum kimliği boş olamaz.", nameof(organizationId));
        }

        return new QuoteCounter
        {
            OrganizationId = organizationId,
            Year = year,
            Last = 0,
        };
    }
}
