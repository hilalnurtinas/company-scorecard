using CompanyScorecard.Application.Features.Collections.Queries.ListRevenueLines;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>RevenueLineItem</c> (spec 0012 Req 1, 2): tutar kuruşlu ve kuruşsuz
/// (<c>AwayFromZero</c>) değişmez kültürde; durum hesaplanır.
/// </summary>
public sealed class RevenueLineItemBody
{
    public required Guid Id { get; init; }

    /// <summary>İŞ-001</summary>
    public required string JobNumber { get; init; }

    public required string CustomerTitle { get; init; }

    /// <summary>YYYY-AA</summary>
    public required string Period { get; init; }

    public required string Amount { get; init; }

    public required string AmountWhole { get; init; }

    public required RevenueLineStatusName Status { get; init; }

    /// <summary>Yalnız overdue.</summary>
    public int? OverdueDays { get; init; }

    /// <summary>Yalnız collected.</summary>
    public DateOnly? CollectedDate { get; init; }

    public static RevenueLineItemBody From(RevenueLineItemResponse item) =>
        new()
        {
            Id = item.Id,
            JobNumber = item.JobNumber,
            CustomerTitle = item.CustomerTitle,
            Period = item.Period,
            Amount = item.Amount,
            AmountWhole = item.AmountWhole,
            Status = JobBody.ToName(item.Status),
            OverdueDays = item.OverdueDays,
            CollectedDate = item.CollectedDate,
        };
}
