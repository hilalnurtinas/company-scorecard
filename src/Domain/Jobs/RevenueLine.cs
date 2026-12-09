using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Jobs;

/// <summary>
/// Gelir planı satırı (spec 0011 Req 7): işin bir döneme düşen planlı tutarı, kuruşuyla
/// (<c>numeric(18,2)</c>). Bu spec'te yalnız işle birlikte BEKLİYOR olarak oluşur; tahsilat ve bölme
/// sonraki spec'lerdedir. GECİKTİ saklanmaz (BR-7).
/// </summary>
public sealed class RevenueLine : ITenantOwned
{
    private RevenueLine() { }

    public Guid Id { get; private set; }

    public Guid OrganizationId { get; private set; }

    public Guid JobId { get; private set; }

    public Period Period { get; private set; }

    public decimal Amount { get; private set; }

    public RevenueLineStatus Status { get; private set; }

    internal static RevenueLine Pending(
        Guid organizationId,
        Guid jobId,
        AllocationLine line,
        DateTimeOffset now
    ) =>
        new()
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = organizationId,
            JobId = jobId,
            Period = line.Period,
            Amount = line.Amount,
            Status = RevenueLineStatus.Pending,
        };
}
