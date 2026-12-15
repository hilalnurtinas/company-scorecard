using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Common.Errors;

/// <summary>
/// İş sonlandırılamaz (spec 0034 Req 1, AC-1): yalnız AKTİF, süresiz aylık tekrarlı ve henüz sonlandırılmamış iş
/// sonlandırılır; süresiz olmayan, sonlandırılmış, TAMAMLANDI ya da İPTAL işte sonlandırma ve önizleme reddedilir.
/// Hiçbir şey yazılmaz.
/// </summary>
public sealed class JobCannotEndException : BusinessException
{
    public const string UserMessage = "Bu iş sonlandırılamaz.";

    public JobCannotEndException()
        : base(UserMessage) { }
}
