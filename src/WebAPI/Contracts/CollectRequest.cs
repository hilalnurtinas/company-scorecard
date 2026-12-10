using System.ComponentModel.DataAnnotations;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>CollectRequest</c> (spec 0012 Req 6). <see cref="Amount"/> tr-TR
/// biçiminde serbest dizedir (<c>250.000,00</c>, spec 0006 Req 3); kural dışı değer alan hatasıyla 400. <see cref="Version"/> satırın açıldığı
/// andaki sürümüdür. Gerçekleşme alanı yoktur: gerçekleşme yalnız tahsilattan oluşur (BR-9).
/// </summary>
public sealed class CollectRequest
{
    /// <summary>tr-TR biçimi; 0,01 ≤ tutar ≤ satır tutarı, en çok 2 ondalık.</summary>
    [Required(AllowEmptyStrings = true)]
    public required string Amount { get; init; }

    /// <summary>Kazanma tarihi ≤ tarih ≤ bugün (kurumun saat dilimi).</summary>
    public required DateOnly Date { get; init; }

    /// <summary>En çok 500 karakter.</summary>
    public string? Note { get; init; }

    public required uint Version { get; init; }
}
