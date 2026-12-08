using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Common.Errors;

/// <summary>
/// Teklif, kullanıcı açtıktan sonra başkası tarafından kaydedilmiş (iyimser kilit, spec 0006 Req 4):
/// ikinci kayıt reddedilir, birincinin değişikliği korunur.
/// </summary>
public sealed class QuoteConcurrencyConflictException : BusinessException
{
    public const string UserMessage =
        "Bu teklif siz düzenlerken başka biri tarafından değiştirildi.";

    public QuoteConcurrencyConflictException()
        : base(UserMessage) { }
}
