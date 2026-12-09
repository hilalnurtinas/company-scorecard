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

    public required string ContractAmount { get; init; }

    public required DateOnly WonDate { get; init; }

    public required AllocationTemplateName Template { get; init; }

    /// <summary>Tek seferlikte 1.</summary>
    public required int Installments { get; init; }

    /// <summary>YYYY-AA</summary>
    public required string StartPeriod { get; init; }

    public required IReadOnlyList<RevenueLineBody> Lines { get; init; }

    public static JobBody From(JobResponse job) =>
        new()
        {
            Id = job.Id,
            Number = job.Number,
            Status = job.Status switch
            {
                JobStatus.Active => JobStatusName.Active,
                _ => throw new InvalidOperationException("Bilinmeyen iş durumu."),
            },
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
        };

    public static RevenueLineStatusName ToName(RevenueLineDisplayStatus status) =>
        status switch
        {
            RevenueLineDisplayStatus.Pending => RevenueLineStatusName.Pending,
            RevenueLineDisplayStatus.Overdue => RevenueLineStatusName.Overdue,
            RevenueLineDisplayStatus.Collected => RevenueLineStatusName.Collected,
            _ => throw new InvalidOperationException("Bilinmeyen satır durumu."),
        };

    public static AllocationTemplateName ToName(AllocationTemplate template) =>
        template switch
        {
            AllocationTemplate.OneTime => AllocationTemplateName.OneTime,
            AllocationTemplate.EqualInstallments => AllocationTemplateName.EqualInstallments,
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

/// <summary>Dağıtım şablonunun dış adı. 1'den başlar: 0 "yok" demektir ve isteğe bağlı alanlarda yazılmaz.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AllocationTemplateName>))]
public enum AllocationTemplateName
{
    [JsonStringEnumMemberName("one_time")]
    OneTime = 1,

    [JsonStringEnumMemberName("equal_installments")]
    EqualInstallments,
}

/// <summary>İş durumunun dış adı (<c>active</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<JobStatusName>))]
public enum JobStatusName
{
    [JsonStringEnumMemberName("active")]
    Active = 1,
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
}
