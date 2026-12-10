using System.ComponentModel.DataAnnotations;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>SetTargetRequest</c> (spec 0015 Req 7). <see cref="Amount"/> tr-TR
/// kuruşsuz serbest dizedir (<c>450.000</c> ya da <c>450000</c>); kural dışı değer alan hatasıyla 400, boş dize
/// de (kaldırma ayrı uçtur, plan A-1). <see cref="Version"/> var olan hedef kaydının sürümüdür; ilk kez konan
/// hedefte gönderilmez. Gerçekleşme alanı yoktur (değişmez 1).
/// </summary>
public sealed class SetTargetRequest
{
    /// <summary>tr-TR kuruşsuz: 1 ≤ tutar ≤ 999.999.999.999.</summary>
    [Required(AllowEmptyStrings = true)]
    public required string Amount { get; init; }

    public uint? Version { get; init; }
}
