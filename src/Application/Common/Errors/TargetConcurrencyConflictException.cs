using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Common.Errors;

/// <summary>
/// Hedef, kullanıcı açtıktan sonra başkası tarafından değiştirilmiş ya da ilk kez konmuş (iyimser kilit ve
/// benzersiz dönem; spec 0015 Req 11, plan R5): değişiklik reddedilir, hiçbir şey yazılmaz.
/// </summary>
public sealed class TargetConcurrencyConflictException : BusinessException
{
    public const string UserMessage = "Bu hedef siz düzenlerken değişti. Hedef kaydedilmedi.";

    public TargetConcurrencyConflictException()
        : base(UserMessage) { }
}
