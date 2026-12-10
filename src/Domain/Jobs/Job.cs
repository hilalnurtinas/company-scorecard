using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Customers;

namespace CompanyScorecard.Domain.Jobs;

/// <summary>
/// İş (sözleşme; spec 0011 Req 7, BR-4): kazanılan tekliften açılır, <c>İŞ-NNN</c> numarasını alır
/// (<see cref="JobNumber"/>), durumu AKTİF'tir. Sözleşme tutarı teklifin geçerli (son gönderilmiş)
/// sürümünün tutarıdır ve değişmez. Gelir planı satırları <see cref="Allocation"/> ile işle birlikte
/// üretilir; satır toplamı her zaman sözleşme tutarına eşittir (BR-6, değişmez 2). Bir teklif için en
/// fazla bir iş vardır (veritabanında benzersiz indeks).
/// </summary>
public sealed class Job : ITenantOwned
{
    private readonly List<RevenueLine> _lines = [];

    private Job() { }

    public Guid Id { get; private set; }

    public Guid OrganizationId { get; private set; }

    /// <summary>Kurum içi sıra (sayaçtan).</summary>
    public int Sequence { get; private set; }

    /// <summary>Görünen numara (<see cref="JobNumber"/>); saklanır, değişmez.</summary>
    public string Number { get; private set; } = string.Empty;

    /// <summary>
    /// Arama anahtarı (spec 0012 Req 3, plan R6): katlanmış iş numarası (<c>İŞ-001</c> → <c>is-001</c>,
    /// <see cref="CustomerText.Fold"/>); arama metni de aynı katlamayla aranır.
    /// </summary>
    public string SearchKey { get; private set; } = string.Empty;

    /// <summary>Kaynak teklif.</summary>
    public Guid QuoteId { get; private set; }

    public Guid CustomerId { get; private set; }

    /// <summary>KDV hariç sözleşme tutarı, kuruşuyla.</summary>
    public decimal ContractAmount { get; private set; }

    public DateOnly WonDate { get; private set; }

    public JobStatus Status { get; private set; }

    public AllocationTemplate Template { get; private set; }

    /// <summary>Taksit sayısı; tek seferlikte 1.</summary>
    public int Installments { get; private set; }

    public Period StartPeriod { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Plan satırları, dönem sırasıyla.</summary>
    public IReadOnlyList<RevenueLine> Lines => _lines;

    /// <summary>
    /// Kazanılan tekliften işi ve planını açar. Dağıtım girdileri kurala uymuyorsa (asıl kullanıcı
    /// doğrulaması Application'dadır; bu son savunmadır) istisna atılır.
    /// </summary>
    public static Job OpenFromQuote(
        Guid organizationId,
        JobNumber number,
        Guid quoteId,
        Guid customerId,
        decimal contractAmount,
        DateOnly wonDate,
        AllocationTemplate template,
        int? installments,
        Period startPeriod,
        DateTimeOffset now
    )
    {
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("Kurum kimliği boş olamaz.", nameof(organizationId));
        }

        if (quoteId == Guid.Empty)
        {
            throw new ArgumentException("Kaynak teklif zorunludur.", nameof(quoteId));
        }

        if (customerId == Guid.Empty)
        {
            throw new ArgumentException("Müşteri zorunludur.", nameof(customerId));
        }

        var plan = Allocation.Plan(contractAmount, template, installments, startPeriod, wonDate);
        if (!plan.IsValid)
        {
            throw new ArgumentException("Dağıtım girdileri kurala uymuyor.", nameof(installments));
        }

        var job = new Job
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = organizationId,
            Sequence = number.Sequence,
            Number = number.ToString(),
            SearchKey = CustomerText.Fold(number.ToString()),
            QuoteId = quoteId,
            CustomerId = customerId,
            ContractAmount = contractAmount,
            WonDate = wonDate,
            Status = JobStatus.Active,
            Template = template,
            Installments = plan.Lines.Count,
            StartPeriod = startPeriod,
            CreatedAt = now,
        };
        job._lines.AddRange(
            plan.Lines.Select(line => RevenueLine.Pending(organizationId, job.Id, line, now))
        );
        return job;
    }
}
