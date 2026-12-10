using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Common.Errors;

/// <summary>Satır zaten tahsil edilmiş (spec 0012, AC-10): ikinci tahsilat reddedilir, hiçbir şey yazılmaz.</summary>
public sealed class RevenueLineAlreadyCollectedException : BusinessException
{
    public const string UserMessage = "Bu satır zaten tahsil edilmiş.";

    public RevenueLineAlreadyCollectedException()
        : base(UserMessage) { }
}
