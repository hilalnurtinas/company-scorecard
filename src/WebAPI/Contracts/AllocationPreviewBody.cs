using CompanyScorecard.Application.Features.Quotes.Queries.GetWinPreview;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>AllocationPreview</c> (spec 0011 Req 6): oluşacak satırlar ve
/// toplam; tutarlar değişmez kültürde tam tutar, önyüz yalnız biçimlendirir.
/// </summary>
public sealed class AllocationPreviewBody
{
    /// <summary>Sözleşme tutarı = geçerli (son gönderilmiş) sürüm tutarı.</summary>
    public required string ContractAmount { get; init; }

    public required IReadOnlyList<AllocationLineBody> Lines { get; init; }

    /// <summary>Satır toplamı (sözleşme tutarına eşit).</summary>
    public required string Total { get; init; }

    public static AllocationPreviewBody From(AllocationPreviewResponse preview) =>
        new()
        {
            ContractAmount = preview.ContractAmount,
            Lines =
            [
                .. preview.Lines.Select(l => new AllocationLineBody
                {
                    Period = l.Period,
                    Amount = l.Amount,
                }),
            ],
            Total = preview.Total,
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>AllocationLine</c>.</summary>
public sealed class AllocationLineBody
{
    /// <summary>YYYY-AA</summary>
    public required string Period { get; init; }

    public required string Amount { get; init; }
}
