using CompanyScorecard.Application.Features.Quotes.Queries.GetWinPreview;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>AllocationPreview</c> (spec 0011 Req 6; spec 0032 plan R3): oluşacak
/// satırlar, toplam ve fark; tutarlar değişmez kültürde tam tutar, önyüz yalnız biçimlendirir.
/// </summary>
public sealed class AllocationPreviewBody
{
    /// <summary>
    /// Sözleşme tutarı = geçerli (son gönderilmiş) sürüm tutarı; aylık tekrarlıda tutar × ay sayısı.
    /// </summary>
    public required string ContractAmount { get; init; }

    public required IReadOnlyList<AllocationLineBody> Lines { get; init; }

    /// <summary>Satır toplamı (elle şablonda geçersiz satırlar 0 sayılır).</summary>
    public required string Total { get; init; }

    /// <summary>
    /// Sözleşme tutarı − satır toplamı, işaretli (elle şablonda kalan &gt; 0, fazla &lt; 0; diğerlerinde 0.00).
    /// </summary>
    public required string Difference { get; init; }

    /// <summary>
    /// Yalnız manual ve hata varken: satır hataları 200 yanıtında, alan → mesajlar (<c>lines</c>,
    /// <c>lines[i].period</c>, <c>lines[i].amount</c>); kazanma aynı hatalarda 400.
    /// </summary>
    public IReadOnlyDictionary<string, string[]>? Errors { get; init; }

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
            Difference = preview.Difference,
            Errors = preview.Errors,
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>AllocationLine</c>.</summary>
public sealed class AllocationLineBody
{
    /// <summary>YYYY-AA</summary>
    public required string Period { get; init; }

    public required string Amount { get; init; }
}
