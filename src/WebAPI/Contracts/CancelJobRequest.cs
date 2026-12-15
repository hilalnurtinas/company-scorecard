using System.ComponentModel.DataAnnotations;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>CancelJobRequest</c> (spec 0031 Req 5): gerekçe zorunlu, kırpılmış en çok 500
/// karakter, yalnız boşluk boş sayılır — kural dışı değer <c>reason</c> alan hatasıyla 400 (boş değer doğrulayıcıya
/// ulaşır; mesaj değeri içermez). <see cref="Version"/> işin açıldığı andaki sürümüdür.
/// </summary>
public sealed class CancelJobRequest
{
    /// <summary>Zorunlu; kırpılmış en çok 500 karakter.</summary>
    [Required(AllowEmptyStrings = true)]
    public required string Reason { get; init; }

    public required uint Version { get; init; }
}
