using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Common.Errors;

/// <summary>
/// Satırın işi kapalı (TAMAMLANDI ya da İPTAL; spec 0031 Req 9, AC-6): tahsilat ve tahsilatı geri alma reddedilir,
/// hiçbir şey yazılmaz.
/// </summary>
public sealed class RevenueLineJobClosedException : BusinessException
{
    public const string CollectMessage = "Bu iş kapalı; tahsilat yapılamaz.";

    public const string ReverseMessage = "Bu iş kapalı; tahsilat geri alınamaz.";

    private RevenueLineJobClosedException(string message)
        : base(message) { }

    public static RevenueLineJobClosedException OnCollect() => new(CollectMessage);

    public static RevenueLineJobClosedException OnReverse() => new(ReverseMessage);
}
