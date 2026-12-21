using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Common.Errors;

/// <summary>
/// Yenileme reddedildi (spec 0039 Req 2, 5, 6): token yok, tanınmıyor, süresi dolmuş, zincir iptal edilmiş ya da
/// kullanıcının rolü/erişimi değişmiş. Bütün durumlar aynı istisna ve aynı yanıttır (401 <c>auth.refresh_invalid</c>);
/// ileti token, özet ya da kimlik taşımaz.
/// </summary>
public sealed class RefreshSessionInvalidException : BusinessException
{
    public const string UserMessage = "Oturumunuz sona erdi. Yeniden giriş yapın.";

    public RefreshSessionInvalidException()
        : base(UserMessage) { }
}
