using System.Text.Json.Serialization;
using CompanyScorecard.Application.Features.Collections;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>RevenueLineDetail</c> (spec 0012 Req 5): satır paneli ve geçmişi.
/// <see cref="Version"/> tahsilat ve geri alma isteğinde geri gönderilir (iyimser kilit). Spec 0013:
/// <see cref="ReversalPreview"/> yalnız TAHSİL EDİLDİ satırda. Spec 0036: teklif kimliği ve numarası yalnız tekliften açılan
/// işte, <see cref="Subject"/> yalnız teklifsiz işte; <see cref="WonDate"/> teklifsiz işte sözleşme tarihidir.
/// </summary>
public sealed class RevenueLineDetailBody
{
    public required Guid Id { get; init; }

    /// <summary>Satırın işi (spec 0037: iş paneli bağlantısı).</summary>
    public required Guid JobId { get; init; }

    public required string JobNumber { get; init; }

    public required string CustomerTitle { get; init; }

    /// <summary>Yalnız tekliften açılan işte (spec 0036: teklifsiz işte yok).</summary>
    public Guid? QuoteId { get; init; }

    /// <summary>TKF-2026-041; yalnız tekliften açılan işte.</summary>
    public string? QuoteNumber { get; init; }

    /// <summary>Yalnız teklifsiz işte: konu (spec 0036).</summary>
    public string? Subject { get; init; }

    /// <summary>Kazanma tarihi; teklifsiz işte sözleşme tarihi (spec 0036).</summary>
    public required DateOnly WonDate { get; init; }

    /// <summary>YYYY-AA</summary>
    public required string Period { get; init; }

    public required string Amount { get; init; }

    public required RevenueLineStatusName Status { get; init; }

    /// <summary>Yalnız overdue.</summary>
    public int? OverdueDays { get; init; }

    /// <summary>Yalnız collected.</summary>
    public DateOnly? CollectedDate { get; init; }

    public string? Note { get; init; }

    /// <summary>Kaydeden kullanıcının adı.</summary>
    public string? CollectedBy { get; init; }

    public DateTimeOffset? CollectedAt { get; init; }

    public required uint Version { get; init; }

    public required IReadOnlyList<RevenueLineEventBody> Events { get; init; }

    /// <summary>
    /// Yalnız TAHSİL EDİLDİ satırda (spec 0013). Null olamaz bildirilir ki OpenAPI'de sözleşmedeki
    /// <c>$ref</c> üretilsin; yoksa yazılmaz (Known traps).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ReversalPreviewBody ReversalPreview { get; init; } = null!;

    /// <summary>İşin durumu (spec 0031 Req 9): kapalı işte tahsilat ve geri alma yoktur.</summary>
    public required JobStatusName JobStatus { get; init; }

    public static RevenueLineDetailBody From(RevenueLineDetailResponse line) =>
        new()
        {
            Id = line.Id,
            JobId = line.JobId,
            JobNumber = line.JobNumber,
            CustomerTitle = line.CustomerTitle,
            QuoteId = line.QuoteId,
            QuoteNumber = line.QuoteNumber,
            Subject = line.Subject,
            WonDate = line.WonDate,
            Period = line.Period,
            Amount = line.Amount,
            Status = JobBody.ToName(line.Status),
            OverdueDays = line.OverdueDays,
            CollectedDate = line.CollectedDate,
            Note = line.Note,
            CollectedBy = line.CollectedBy,
            CollectedAt = line.CollectedAt,
            Version = line.Version,
            Events = [.. line.Events.Select(RevenueLineEventBody.From)],
            ReversalPreview = line.ReversalPreview is { } preview
                ? ReversalPreviewBody.From(preview)
                : null!,
            JobStatus = JobBody.ToName(line.JobStatus),
        };
}

/// <summary>
/// <c>contracts/openapi.json</c> → <c>ReversalPreview</c> (spec 0013 Req 2): gerçekleşmesi düşecek ay
/// (<c>YYYY-AA</c>), geçmiş ay işareti, geri almadan sonraki gecikme günü ve bölünmüş satırın kalan tutarı;
/// sunucu hesaplar.
/// </summary>
public sealed class ReversalPreviewBody
{
    /// <summary>YYYY-AA</summary>
    public required string ActualMonth { get; init; }

    public required bool PastMonth { get; init; }

    public int? OverdueDaysAfter { get; init; }

    public string? SplitRemainderAmount { get; init; }

    public static ReversalPreviewBody From(ReversalPreviewResponse preview) =>
        new()
        {
            ActualMonth = preview.ActualMonth,
            PastMonth = preview.PastMonth,
            OverdueDaysAfter = preview.OverdueDaysAfter,
            SplitRemainderAmount = preview.SplitRemainderAmount,
        };
}
