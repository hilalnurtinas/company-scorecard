using CompanyScorecard.Application.Features.Collections;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>RevenueLineDetail</c> (spec 0012 Req 5): satır paneli ve geçmişi.
/// <see cref="Version"/> tahsilat isteğinde geri gönderilir (iyimser kilit).
/// </summary>
public sealed class RevenueLineDetailBody
{
    public required Guid Id { get; init; }

    public required string JobNumber { get; init; }

    public required string CustomerTitle { get; init; }

    public required Guid QuoteId { get; init; }

    /// <summary>TKF-2026-041</summary>
    public required string QuoteNumber { get; init; }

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

    public static RevenueLineDetailBody From(RevenueLineDetailResponse line) =>
        new()
        {
            Id = line.Id,
            JobNumber = line.JobNumber,
            CustomerTitle = line.CustomerTitle,
            QuoteId = line.QuoteId,
            QuoteNumber = line.QuoteNumber,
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
        };
}
