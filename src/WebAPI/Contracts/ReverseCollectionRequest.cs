using System.ComponentModel.DataAnnotations;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>ReverseCollectionRequest</c> (spec 0013 Req 2): gerekçe zorunlu, en çok
/// 500 karakter, yalnız boşluk boş sayılır — kural dışı değer <c>reason</c> alan hatasıyla 400 (boş değer
/// doğrulayıcıya ulaşır; mesaj değeri içermez). <see cref="Version"/> satırın açıldığı andaki sürümüdür.
/// Tutar ya da gerçekleşme alanı yoktur: geri almada hesap yoktur (BR-9).
/// </summary>
public sealed class ReverseCollectionRequest
{
    /// <summary>Zorunlu; en çok 500 karakter.</summary>
    [Required(AllowEmptyStrings = true)]
    public required string Reason { get; init; }

    public required uint Version { get; init; }
}
