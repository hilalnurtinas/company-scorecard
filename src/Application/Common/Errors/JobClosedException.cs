using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Common.Errors;

/// <summary>
/// İş kapalı (TAMAMLANDI ya da İPTAL; spec 0031 Req 1, AC-6): son durumdan ikinci geçiş yoktur, hiçbir şey yazılmaz.
/// </summary>
public sealed class JobClosedException : BusinessException
{
    public const string UserMessage = "Bu iş kapalı; durumu değiştirilemez.";

    public JobClosedException()
        : base(UserMessage) { }
}
