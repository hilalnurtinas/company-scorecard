using System.Text.Json.Serialization;
using CompanyScorecard.Application.Features.Jobs.Queries.GetJobForQuote;
using CompanyScorecard.Domain.Jobs;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>Job</c> (spec 0011 Req 13): iş ve gelir planı satırları (dönem ve
/// oluşma sırasıyla). Tutarlar değişmez kültürde tam tutar. Spec 0012 Req 14: satır kimliği, üç durum ve
/// GECİKTİ'de gün sayısı.
/// </summary>
public sealed class JobBody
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

    /// <summary>İyimser sürüm (spec 0031); geçiş isteğinde geri gönderilir.</summary>
    public required uint Version { get; init; }

    /// <summary>Yalnız kapalı işte: kapanış günü (kurum takvimi).</summary>
    public DateOnly? ClosedOn { get; init; }

    /// <summary>Yalnız kapalı işte: kapatan kullanıcının adı.</summary>
    public string? ClosedBy { get; init; }

    /// <summary>Yalnız İPTAL: gerekçe (olay kaydında saklanmaz).</summary>
    public string? CancelReason { get; init; }

    /// <summary>Sunucunun hesapladığı satır özeti (spec 0031, plan R8).</summary>
    public required JobLineSummaryBody LineSummary { get; init; }

    /// <summary>
    /// Yalnız aylık tekrarlı: aylık bedel, değişmez kültür (bitişlide sözleşme ÷ ay sayısı; süresizde saklanan bedel —
    /// spec 0033).
    /// </summary>
    public string? MonthlyAmount { get; init; }

    /// <summary>Yalnız sonlandırılmış süresiz işte: son ay, YYYY-AA (spec 0034).</summary>
    public string? EndedPeriod { get; init; }

    /// <summary>Yalnız sonlandırılmış süresiz işte: sonlandırma günü (kurum takvimi).</summary>
    public DateOnly? EndedOn { get; init; }

    /// <summary>Yalnız sonlandırılmış süresiz işte: sonlandıran kullanıcının adı.</summary>
    public string? EndedBy { get; init; }

    public static JobBody From(JobResponse job) =>
        new()
        {
            Id = job.Id,
            Number = job.Number,
            Status = ToName(job.Status),
            ContractAmount = job.ContractAmount,
            WonDate = job.WonDate,
            Template = ToName(job.Template),
            Installments = job.Installments,
            StartPeriod = job.StartPeriod,
            Lines =
            [
                .. job.Lines.Select(l => new RevenueLineBody
                {
                    Id = l.Id,
                    Period = l.Period,
                    Amount = l.Amount,
                    Status = ToName(l.Status),
                    OverdueDays = l.OverdueDays,
                }),
            ],
            Version = job.Version,
            ClosedOn = job.ClosedOn,
            ClosedBy = job.ClosedBy,
            CancelReason = job.CancelReason,
            LineSummary = new JobLineSummaryBody
            {
                CollectedCount = job.LineSummary.CollectedCount,
                CollectedAmount = job.LineSummary.CollectedAmount,
                OpenCount = job.LineSummary.OpenCount,
                OpenAmount = job.LineSummary.OpenAmount,
            },
            MonthlyAmount = job.MonthlyAmount,
            EndedPeriod = job.EndedPeriod,
            EndedOn = job.EndedOn,
            EndedBy = job.EndedBy,
        };

    public static JobStatusName ToName(JobStatus status) =>
        status switch
        {
            JobStatus.Active => JobStatusName.Active,
            JobStatus.Completed => JobStatusName.Completed,
            JobStatus.Cancelled => JobStatusName.Cancelled,
            _ => throw new InvalidOperationException("Bilinmeyen iş durumu."),
        };

    public static RevenueLineStatusName ToName(RevenueLineDisplayStatus status) =>
        status switch
        {
            RevenueLineDisplayStatus.Pending => RevenueLineStatusName.Pending,
            RevenueLineDisplayStatus.Overdue => RevenueLineStatusName.Overdue,
            RevenueLineDisplayStatus.Collected => RevenueLineStatusName.Collected,
            RevenueLineDisplayStatus.Cancelled => RevenueLineStatusName.Cancelled,
            _ => throw new InvalidOperationException("Bilinmeyen satır durumu."),
        };

    public static AllocationTemplateName ToName(AllocationTemplate template) =>
        template switch
        {
            AllocationTemplate.OneTime => AllocationTemplateName.OneTime,
            AllocationTemplate.EqualInstallments => AllocationTemplateName.EqualInstallments,
            AllocationTemplate.Recurring => AllocationTemplateName.Recurring,
            AllocationTemplate.Manual => AllocationTemplateName.Manual,
            AllocationTemplate.RecurringOpenEnded => AllocationTemplateName.RecurringOpenEnded,
            _ => throw new InvalidOperationException("Bilinmeyen dağıtım şablonu."),
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>RevenueLine</c>.</summary>
public sealed class RevenueLineBody
{
    public required Guid Id { get; init; }

    /// <summary>YYYY-AA</summary>
    public required string Period { get; init; }

    public required string Amount { get; init; }

    public required RevenueLineStatusName Status { get; init; }

    /// <summary>Yalnız overdue: dönemin son gününden bugüne geçen gün.</summary>
    public int? OverdueDays { get; init; }
}

/// <summary>
/// <c>contracts/openapi.json</c> → <c>JobLineSummary</c> (spec 0031 Req 4, 5): tahsil edilmiş ve tahsil edilmemiş satır
/// sayısı ve tutarı (tam tutar, değişmez kültür); önyüz toplamaz.
/// </summary>
public sealed class JobLineSummaryBody
{
    public required int CollectedCount { get; init; }

    public required string CollectedAmount { get; init; }

    public required int OpenCount { get; init; }

    public required string OpenAmount { get; init; }
}

/// <summary>Dağıtım şablonunun dış adı. 1'den başlar: 0 "yok" demektir ve isteğe bağlı alanlarda yazılmaz.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AllocationTemplateName>))]
public enum AllocationTemplateName
{
    [JsonStringEnumMemberName("one_time")]
    OneTime = 1,

    [JsonStringEnumMemberName("equal_installments")]
    EqualInstallments,

    /// <summary>Aylık tekrarlı, bitişli (spec 0032).</summary>
    [JsonStringEnumMemberName("recurring")]
    Recurring,

    /// <summary>Elle (spec 0032).</summary>
    [JsonStringEnumMemberName("manual")]
    Manual,

    /// <summary>Süresiz aylık tekrarlı (spec 0033).</summary>
    [JsonStringEnumMemberName("recurring_open_ended")]
    RecurringOpenEnded,
}

/// <summary>İş durumunun dış adı (<c>active</c> · <c>completed</c> · <c>cancelled</c>; spec 0031).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<JobStatusName>))]
public enum JobStatusName
{
    [JsonStringEnumMemberName("active")]
    Active = 1,

    [JsonStringEnumMemberName("completed")]
    Completed,

    [JsonStringEnumMemberName("cancelled")]
    Cancelled,
}

/// <summary>
/// Plan satırı durumunun dış adı (<c>pending</c> · <c>overdue</c> · <c>collected</c>); overdue saklanmaz,
/// hesaplanır (BR-7).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<RevenueLineStatusName>))]
public enum RevenueLineStatusName
{
    [JsonStringEnumMemberName("pending")]
    Pending = 1,

    [JsonStringEnumMemberName("overdue")]
    Overdue,

    [JsonStringEnumMemberName("collected")]
    Collected,

    /// <summary>İptal edilmiş işin tahsil edilmemiş satırı (spec 0031; saklanmaz).</summary>
    [JsonStringEnumMemberName("cancelled")]
    Cancelled,
}
