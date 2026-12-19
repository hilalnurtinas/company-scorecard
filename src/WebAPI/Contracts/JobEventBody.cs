using System.Text.Json.Serialization;
using CompanyScorecard.Application.Features.Jobs.Queries.GetJob;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>JobEvent</c> (spec 0037 Req 7): iş düzeyindeki olay; tahsilat, bölme ve geri alma
/// olayları burada yok; iptal gerekçesi olayda yok. Teklif numarası yalnız <c>won</c>'da, son ay yalnız
/// <c>job_ended</c>'da.
/// </summary>
public sealed class JobEventBody
{
    public required JobEventTypeName Type { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }

    public required string UserName { get; init; }

    /// <summary>Yalnız won: kazanılan teklifin numarası.</summary>
    public string? QuoteNumber { get; init; }

    /// <summary>Yalnız job_ended: son ay, YYYY-AA.</summary>
    public string? EndPeriod { get; init; }

    public static JobEventBody From(JobEventResponse view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return new()
        {
            Type = view.Kind switch
            {
                JobEventKind.Won => JobEventTypeName.Won,
                JobEventKind.JobOpened => JobEventTypeName.JobOpened,
                JobEventKind.JobEnded => JobEventTypeName.JobEnded,
                JobEventKind.JobCompleted => JobEventTypeName.JobCompleted,
                JobEventKind.JobCancelled => JobEventTypeName.JobCancelled,
                _ => throw new InvalidOperationException("Bilinmeyen iş olayı."),
            },
            OccurredAt = view.OccurredAt,
            UserName = view.UserName,
            QuoteNumber = view.QuoteNumber,
            EndPeriod = view.EndPeriod,
        };
    }
}

/// <summary>
/// İş olayının dış adı (<c>won</c> · <c>job_opened</c> · <c>job_ended</c> · <c>job_completed</c> ·
/// <c>job_cancelled</c>).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<JobEventTypeName>))]
public enum JobEventTypeName
{
    /// <summary>İşin teklifi kazanıldı (varlık teklif).</summary>
    [JsonStringEnumMemberName("won")]
    Won = 1,

    /// <summary>Teklifsiz iş açıldı (spec 0036).</summary>
    [JsonStringEnumMemberName("job_opened")]
    JobOpened,

    /// <summary>Süresiz iş sonlandırıldı (spec 0034).</summary>
    [JsonStringEnumMemberName("job_ended")]
    JobEnded,

    /// <summary>İş tamamlandı (spec 0031).</summary>
    [JsonStringEnumMemberName("job_completed")]
    JobCompleted,

    /// <summary>İş iptal edildi (spec 0031).</summary>
    [JsonStringEnumMemberName("job_cancelled")]
    JobCancelled,
}
