using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Common.Errors;

/// <summary>
/// Satır, kullanıcı açtıktan sonra başkası tarafından değiştirilmiş (iyimser kilit; spec 0012 Req 13, 0007
/// deseni): tahsilat reddedilir, hiçbir şey yazılmaz.
/// </summary>
public sealed class RevenueLineConcurrencyConflictException : BusinessException
{
    public const string UserMessage = "Bu satır siz işlem yaparken değişti.";

    public RevenueLineConcurrencyConflictException()
        : base(UserMessage) { }
}
