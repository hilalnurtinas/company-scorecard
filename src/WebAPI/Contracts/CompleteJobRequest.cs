namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>CompleteJobRequest</c> (spec 0031 Req 3): yalnız işin açıldığı andaki sürümü
/// (iyimser kilit). Tarih alanı yoktur: kapanış günü işlem günüdür (Req 10).
/// </summary>
public sealed class CompleteJobRequest
{
    public required uint Version { get; init; }
}
