using CompanyScorecard.Application.Common.Errors;

namespace CompanyScorecard.WebAPI.Errors;

/// <summary>Kullanıcıya gösterilen Türkçe hata başlıkları.</summary>
public static class ProblemTitles
{
    public const string CustomerTitleTaken =
        "Aktarım sırasında bir unvan başka bir kartla çakıştı; hiçbir müşteri aktarılmadı. Yeniden deneyin.";
    public const string Unauthenticated = "Oturum açmanız gerekiyor.";

    /// <summary>Spec 0024 Req 8.</summary>
    public const string SessionExpired = "Oturumunuz sona erdi. Yeniden giriş yapın.";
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
    public const string JobClosed = JobClosedException.UserMessage;
    public const string JobHasOpenLines = JobHasOpenLinesException.UserMessage;
    public const string JobOpenEnded = JobOpenEndedException.UserMessage;
    public const string JobCannotEnd = JobCannotEndException.UserMessage;
    public const string TargetConcurrencyConflict = TargetConcurrencyConflictException.UserMessage;
}
