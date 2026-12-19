using CompanyScorecard.Application.Features.Jobs.Queries.GetJob;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>JobDetail</c> (spec 0037): <c>Job</c>'un bütün alanları (aynı eşleme —
/// <see cref="JobBody.From"/>) + müşteri unvanı, kaynak ve iş olayları. Tutarlar ve özet sunucudan; önyüz hesaplamaz.
/// </summary>
public sealed class JobDetailBody
{
    public required Guid Id { get; init; }

    /// <summary>İŞ-001</summary>
    public required string Number { get; init; }

    public required JobStatusName Status { get; init; }

    /// <summary>
    /// Tam tutar, değişmez kültür; süresiz aylık tekrarlıda o ana kadar planlanan satırların toplamı, plan uzadıkça
    /// artar (spec 0033).
    /// </summary>
    public required string ContractAmount { get; init; }

    public required DateOnly WonDate { get; init; }

    public required AllocationTemplateName Template { get; init; }

    /// <summary>
    /// Satır sayısı: tek seferlikte 1, eşit taksitte taksit, aylık tekrarlıda ay sayısı, elle şablonda satır
    /// sayısı (iş açılışında); süresizde ilk plandaki satır sayısı.
    /// </summary>
    public required int Installments { get; init; }

    /// <summary>YYYY-AA</summary>
    public required string StartPeriod { get; init; }

    public required IReadOnlyList<RevenueLineBody> Lines { get; init; }

    /// <summary>İyimser sürüm; geçiş isteğinde geri gönderilir.</summary>
    public required uint Version { get; init; }

    /// <summary>Yalnız kapalı işte: kapanış günü (kurum takvimi).</summary>
    public DateOnly? ClosedOn { get; init; }

    /// <summary>Yalnız kapalı işte: kapatan kullanıcının adı.</summary>
    public string? ClosedBy { get; init; }

    /// <summary>Yalnız İPTAL: gerekçe (olay kaydında saklanmaz — spec 0031 Req 11).</summary>
    public string? CancelReason { get; init; }

    public required JobLineSummaryBody LineSummary { get; init; }

    /// <summary>Yalnız aylık tekrarlı: aylık bedel, değişmez kültür.</summary>
    public string? MonthlyAmount { get; init; }

    /// <summary>Yalnız sonlandırılmış süresiz işte: son ay, YYYY-AA (spec 0034).</summary>
    public string? EndedPeriod { get; init; }

    /// <summary>Yalnız sonlandırılmış süresiz işte: sonlandırma günü (kurum takvimi).</summary>
    public DateOnly? EndedOn { get; init; }

    /// <summary>Yalnız sonlandırılmış süresiz işte: sonlandıran kullanıcının adı.</summary>
    public string? EndedBy { get; init; }

    public required string CustomerTitle { get; init; }

    /// <summary>Yalnız tekliften açılan işte.</summary>
    public Guid? QuoteId { get; init; }

    /// <summary>TKF-2026-021; yalnız tekliften açılan işte.</summary>
    public string? QuoteNumber { get; init; }

    /// <summary>Yalnız teklifsiz işte: konu (spec 0036).</summary>
    public string? Subject { get; init; }

    /// <summary>İş düzeyindeki olaylar, eskiden yeniye.</summary>
    public required IReadOnlyList<JobEventBody> Events { get; init; }

    public static JobDetailBody From(JobDetailResponse detail)
    {
        ArgumentNullException.ThrowIfNull(detail);
        var job = JobBody.From(detail.Job);
        return new()
        {
            Id = job.Id,
            Number = job.Number,
            Status = job.Status,
            ContractAmount = job.ContractAmount,
            WonDate = job.WonDate,
            Template = job.Template,
            Installments = job.Installments,
            StartPeriod = job.StartPeriod,
            Lines = job.Lines,
            Version = job.Version,
            ClosedOn = job.ClosedOn,
            ClosedBy = job.ClosedBy,
            CancelReason = job.CancelReason,
            LineSummary = job.LineSummary,
            MonthlyAmount = job.MonthlyAmount,
            EndedPeriod = job.EndedPeriod,
            EndedOn = job.EndedOn,
            EndedBy = job.EndedBy,
            CustomerTitle = detail.CustomerTitle,
            QuoteId = detail.QuoteId,
            QuoteNumber = detail.QuoteNumber,
            Subject = detail.Subject,
            Events = [.. detail.Events.Select(JobEventBody.From)],
        };
    }
}
