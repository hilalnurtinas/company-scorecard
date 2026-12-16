using CompanyScorecard.Domain.Jobs;
using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Common.Errors;

/// <summary>
/// İş, kullanıcı açtıktan sonra değişti (iyimser kilit ya da eşzamanlı satır işlemi; spec 0031 Req 13, AC-7): geçiş
/// reddedilir, hiçbir şey yazılmaz. İleti denenen geçişe göredir; gerekçe iletiye girmez.
/// </summary>
public sealed class JobConcurrencyConflictException : BusinessException
{
    public const string CompleteMessage = "Bu iş siz işlem yaparken değişti. İş tamamlanmadı.";

    public const string CancelMessage = "Bu iş siz işlem yaparken değişti. İş iptal edilmedi.";

    /// <summary>Sonlandırma (spec 0034 Req 9).</summary>
    public const string EndMessage = "Bu iş siz işlem yaparken değişti. İş sonlandırılmadı.";

    /// <param name="attempted">Denenen yeni durum: TAMAMLANDI ya da İPTAL.</param>
    public JobConcurrencyConflictException(JobStatus attempted)
        : base(attempted == JobStatus.Cancelled ? CancelMessage : CompleteMessage) { }

    private JobConcurrencyConflictException(string message)
        : base(message) { }

    /// <summary>Sonlandırma çakışması (spec 0034 Req 9): iş açıldıktan sonra değişti, sonlandırılmadı.</summary>
    public static JobConcurrencyConflictException Ending() => new(EndMessage);
}
