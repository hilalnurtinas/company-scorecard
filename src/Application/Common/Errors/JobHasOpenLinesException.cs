using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Common.Errors;

/// <summary>
/// İşin BEKLİYOR ya da GECİKTİ satırı var (spec 0031 Req 3, AC-2): iş tamamlanamaz, hiçbir şey yazılmaz.
/// </summary>
public sealed class JobHasOpenLinesException : BusinessException
{
    public const string UserMessage = "Tahsil bekleyen satır varken iş tamamlanamaz.";

    public JobHasOpenLinesException()
        : base(UserMessage) { }
}
