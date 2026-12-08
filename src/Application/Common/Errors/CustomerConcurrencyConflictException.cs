using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Common.Errors;

/// <summary>
/// Kart, kullanıcı açtıktan sonra başkası tarafından kaydedilmiş (iyimser kilit, spec 0005 Req 5):
/// ikinci kayıt reddedilir, birincinin değişikliği korunur.
/// </summary>
public sealed class CustomerConcurrencyConflictException : BusinessException
{
    public const string UserMessage = "Bu kart siz düzenlerken başka biri tarafından değiştirildi.";

    public CustomerConcurrencyConflictException()
        : base(UserMessage) { }
}
