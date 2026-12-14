using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Customers;

namespace CompanyScorecard.Domain.Jobs;

/// <summary>
/// İş (sözleşme; spec 0011 Req 7, BR-4): kazanılan tekliften açılır, <c>İŞ-NNN</c> numarasını alır
/// (<see cref="JobNumber"/>), durumu AKTİF'tir. Sözleşme tutarı teklifin geçerli (son gönderilmiş)
/// sürümünün tutarıdır ve değişmez. Gelir planı satırları <see cref="Allocation"/> ile işle birlikte
/// üretilir; satır toplamı her zaman sözleşme tutarına eşittir (BR-6, değişmez 2). Bir teklif için en
/// fazla bir iş vardır (veritabanında benzersiz indeks). Spec 0031 (BR-5): AKTİF iş yalnız <see cref="Complete"/>
/// (tüm satırlar TAHSİL EDİLDİ) ya da <see cref="Cancel"/> (gerekçeyle) ile kapanır; kapanış bilgileri ve gerekçe bir
/// kez yazılır — kapalı işi değiştiren metot yoktur (veritabanı tetikleyicisi de reddeder, plan R3).
/// </summary>
public sealed class Job : ITenantOwned
{
    /// <summary>İptal gerekçesinin (kırpılmış) üst sınırı (spec 0031 Req 5).</summary>
    public const int CancelReasonMaxLength = 500;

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

    /// <summary>Kapanış günü (kurum takvimi; işlem günü, seçilmez — spec 0031 Req 10); AKTİF işte yok.</summary>
    public DateOnly? ClosedOn { get; private set; }

    /// <summary>Kapanış zamanı: sunucu saati (enjekte edilen <see cref="TimeProvider"/>); AKTİF işte yok.</summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>İşi kapatan kullanıcı; AKTİF işte yok.</summary>
    public Guid? ClosedBy { get; private set; }

    /// <summary>İptal gerekçesi (kırpılmış, en çok 500 karakter); yalnız İPTAL işte. Olay kaydına girmez (Req 11).</summary>
    public string? CancelReason { get; private set; }

    /// <summary>İyimser kilit: PostgreSQL <c>xmin</c> (docs/conventions.md, Eşzamanlılık).</summary>
    public uint Version { get; private set; }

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

    /// <summary>
    /// İptal gerekçesinin kuralı (spec 0031 Req 5, AC-5): kırpıldıktan sonra boş olamaz (yalnız boşluk boş sayılır)
    /// ve en çok 500 karakterdir. Uygunsa <c>null</c>.
    /// </summary>
    public static CancelReasonError? CheckReason(string? reason) =>
        RevenueLine.NormalizeNote(reason) switch
        {
            null => CancelReasonError.Missing,
            { Length: > CancelReasonMaxLength } => CancelReasonError.TooLong,
            _ => null,
        };

    /// <summary>
    /// İşi tamamlar (spec 0031 Req 1, 3; BR-5): yalnız AKTİF iş ve yalnız işin tüm satırları TAHSİL EDİLDİ iken.
    /// <paramref name="lines"/> işin tüm satırlarıdır. Kapanış günü, zamanı ve kapatan yazılır; satırlar
    /// değişmez. Kapalı iş, tahsil bekleyen satır, başka işin satırı ya da boş kullanıcı istisnadır (asıl
    /// kullanıcı denetimi Application'dadır; bu son savunmadır).
    /// </summary>
    public void Complete(
        IReadOnlyCollection<RevenueLine> lines,
        Guid userId,
        DateOnly today,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(lines);
        EnsureActive();
        EnsureOwnLines(lines);
        if (lines.Any(l => l.Status != RevenueLineStatus.Collected))
        {
            throw new InvalidOperationException("Tahsil bekleyen satır varken iş tamamlanamaz.");
        }

        Close(JobStatus.Completed, null, userId, today, now);
    }

    /// <summary>
    /// İşi iptal eder (spec 0031 Req 1, 5, 6; BR-5): yalnız AKTİF iş, gerekçe zorunlu (kırpılmış 1–500). Satırlar
    /// silinmez ve değişmez (tutar, dönem, saklanan durum); tahsil edilmemiş satırlar İPTAL görünür
    /// (<see cref="RevenueLineState"/>, saklanmaz). Kapalı iş, kurala uymayan gerekçe ya da boş kullanıcı
    /// istisnadır.
    /// </summary>
    public void Cancel(string? reason, Guid userId, DateOnly today, DateTimeOffset now)
    {
        EnsureActive();
        if (CheckReason(reason) is not null)
        {
            throw new ArgumentException("İptal gerekçesi kurala uymuyor.", nameof(reason));
        }

        Close(JobStatus.Cancelled, RevenueLine.NormalizeNote(reason), userId, today, now);
    }

    private void EnsureActive()
    {
        if (Status != JobStatus.Active)
        {
            throw new InvalidOperationException("İş kapalı; durumu değiştirilemez.");
        }
    }

    private void EnsureOwnLines(IReadOnlyCollection<RevenueLine> lines)
    {
        if (lines.Count == 0 || lines.Any(l => l.JobId != Id))
        {
            throw new ArgumentException("Satırlar bu işin satırları değil.", nameof(lines));
        }
    }

    private void Close(
        JobStatus status,
        string? reason,
        Guid userId,
        DateOnly today,
        DateTimeOffset now
    )
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        Status = status;
        CancelReason = reason;
        ClosedOn = today;
        ClosedAt = now;
        ClosedBy = userId;
    }
}

/// <summary>İptal gerekçesinin neden kabul edilmediği (alan mesajı seçimi için; değer içermez).</summary>
public enum CancelReasonError
{
    /// <summary>Gerekçe yok, boş ya da yalnız boşluk.</summary>
    Missing = 1,

    /// <summary>Gerekçe (kırpılmış) 500 karakterden uzun.</summary>
    TooLong,
}
