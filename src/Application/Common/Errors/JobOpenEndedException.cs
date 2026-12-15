using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Common.Errors;

/// <summary>
/// Süresiz aylık tekrarlı iş tamamlanamaz (spec 0033 Req 6, AC-5): satırların hepsi peşin tahsil edilmiş olsa
/// bile; bitiş yolu sonlandırma spec'indedir. Hiçbir şey yazılmaz.
/// </summary>
public sealed class JobOpenEndedException : BusinessException
{
    public const string UserMessage = "Süresiz iş tamamlanamaz.";

    public JobOpenEndedException()
        : base(UserMessage) { }
}
