using CompanyScorecard.Application.Features.Collections.Queries.ListRevenueLines;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>RevenueLinePage</c> (spec 0012 Req 3): <see cref="Total"/> süzgeç ve
/// aramayla eşleşen, <see cref="OrganizationTotal"/> kurumun tüm satırları.
/// </summary>
public sealed class RevenueLinePageBody
{
    public required IReadOnlyList<RevenueLineItemBody> Items { get; init; }

    public required int Total { get; init; }

    public required int OrganizationTotal { get; init; }

    public required int Page { get; init; }

    public required int PageSize { get; init; }

    public static RevenueLinePageBody From(RevenueLinePageResponse page) =>
        new()
        {
            Items = [.. page.Items.Select(RevenueLineItemBody.From)],
            Total = page.Total,
            OrganizationTotal = page.OrganizationTotal,
            Page = page.Page,
            PageSize = page.PageSize,
        };
}
