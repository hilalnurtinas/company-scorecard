using System.ComponentModel.DataAnnotations;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>EndJobRequest</c> (spec 0034 Req 2, 4): son ay <c>YYYY-AA</c> — kural dışı değer
/// <c>endPeriod</c> alan hatasıyla 400 (boş değer doğrulayıcıya ulaşır). <see cref="Version"/> işin açıldığı andaki
/// sürümüdür.
/// </summary>
public sealed class EndJobRequest
{
    /// <summary>YYYY-AA</summary>
    [Required(AllowEmptyStrings = true)]
    public required string EndPeriod { get; init; }

    public required uint Version { get; init; }
}
