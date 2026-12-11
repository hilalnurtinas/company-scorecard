using CompanyScorecard.Application.Common.Errors;

namespace CompanyScorecard.WebAPI.Errors;

/// <summary>Kullanıcıya gösterilen Türkçe hata başlıkları.</summary>
public static class ProblemTitles
{
    public const string Unauthenticated = "Oturum açmanız gerekiyor.";
    public const string Forbidden = "Bu işlem için yetkiniz yok.";
    public const string ValidationFailed = "İstek geçersiz.";
    public const string NotFound = "Kayıt bulunamadı.";
    public const string ServerError = "Beklenmeyen bir hata oluştu.";
    public const string CustomerDuplicateTitle = DuplicateCustomerTitleException.UserMessage;
    public const string CustomerConcurrencyConflict =
        CustomerConcurrencyConflictException.UserMessage;
    public const string QuoteConcurrencyConflict = QuoteConcurrencyConflictException.UserMessage;
    public const string QuoteInvalidTransition = QuoteInvalidTransitionException.UserMessage;
    public const string QuoteNotEditable = QuoteNotEditableException.UserMessage;
    public const string RevenueLineConcurrencyConflict =
        RevenueLineConcurrencyConflictException.UserMessage;
    public const string RevenueLineAlreadyCollected =
        RevenueLineAlreadyCollectedException.UserMessage;
    public const string RevenueLineNotCollected = RevenueLineNotCollectedException.UserMessage;
    public const string TargetConcurrencyConflict = TargetConcurrencyConflictException.UserMessage;
}
