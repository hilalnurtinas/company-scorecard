namespace CompanyScorecard.Application.Common.Errors;

/// <summary>ProblemDetails <c>code</c> alanının değişmeyen İngilizce değerleri.</summary>
public static class ErrorCodes
{
    public const string InvalidCredentials = "auth.invalid_credentials";
    public const string Unauthenticated = "auth.unauthenticated";

    /// <summary>Oturum sürümü değişti ya da erişim kapandı (spec 0024 Req 8).</summary>
    public const string SessionExpired = "auth.session_expired";
    public const string Forbidden = "auth.forbidden";

    /// <summary>Yenileme token'ı geçersiz (spec 0039): bütün red durumlarında aynı.</summary>
    public const string RefreshInvalid = "auth.refresh_invalid";

    /// <summary>Yenileme/çıkış isteği uygulamanın kökünden gelmiyor (spec 0039 Req 10).</summary>
    public const string OriginRejected = "auth.origin_rejected";

    /// <summary>Giriş, yenileme ya da çıkışta hız sınırı aşıldı (spec 0039 Req 10).</summary>
    public const string RateLimited = "request.rate_limited";
    public const string ValidationFailed = "request.validation_failed";
    public const string NotFound = "resource.not_found";
    public const string BusinessRule = "business.rule_violation";
    public const string ServerError = "server.error";
    public const string CustomerDuplicateTitle = "customer.duplicate_title";
    public const string CustomerConcurrencyConflict = "customer.concurrency_conflict";
    public const string QuoteConcurrencyConflict = "quote.concurrency_conflict";
    public const string QuoteInvalidTransition = "quote.invalid_transition";
    public const string QuoteNotEditable = "quote.not_editable";

    /// <summary>Müşteri bağlantısı yalnız GÖNDERİLDİ teklif için (spec 0029 Req 1).</summary>
    public const string QuoteShareNotSent = "quote.share_not_sent";

    /// <summary>Aynı teklif için eşzamanlı bağlantı oluşturma (spec 0029 Req 3).</summary>
    public const string QuoteShareConcurrencyConflict = "quote.share_concurrency_conflict";
    public const string RevenueLineConcurrencyConflict = "revenue_line.concurrency_conflict";
    public const string RevenueLineAlreadyCollected = "revenue_line.already_collected";
    public const string RevenueLineNotCollected = "revenue_line.not_collected";

    /// <summary>Satırın işi kapalı: tahsilat ve geri alma yok (spec 0031 Req 9).</summary>
    public const string RevenueLineJobClosed = "revenue_line.job_closed";

    /// <summary>İş kapalı: ikinci geçiş yok (spec 0031 Req 1).</summary>
    public const string JobClosed = "job.closed";

    /// <summary>Tahsil bekleyen satırı olan iş tamamlanamaz (spec 0031 Req 3).</summary>
    public const string JobHasOpenLines = "job.has_open_lines";

    /// <summary>Süresiz aylık tekrarlı iş tamamlanamaz (spec 0033 Req 6).</summary>
    public const string JobOpenEnded = "job.open_ended";

    /// <summary>İş sonlandırılamaz: süresiz değil, sonlandırılmış ya da kapalı (spec 0034 Req 1).</summary>
    public const string JobCannotEnd = "job.cannot_end";

    /// <summary>İş, kullanıcı işlem yaparken değişti (spec 0031 Req 13).</summary>
    public const string JobConcurrencyConflict = "job.concurrency_conflict";
    public const string TargetConcurrencyConflict = "target.concurrency_conflict";
    public const string ExpenseConcurrencyConflict = "expense.concurrency_conflict";

    /// <summary>Kullanıcı ya da davet başka biri tarafından değiştirildi (spec 0024 Req 11).</summary>
    public const string UserConcurrencyConflict = "user.concurrency_conflict";

    /// <summary>Sahip kendi rolünü ya da erişimini değiştiremez (spec 0024 Req 9).</summary>
    public const string UserSelfChange = "user.self_change";

    /// <summary>Kurumda en az bir etkin sahip kalmalı (spec 0024 Req 9).</summary>
    public const string UserLastOwner = "user.last_owner";

    /// <summary>Davet bağlantısı geçersiz (spec 0024 Req 4): süresi dolmuş, geri alınmış, kullanılmış ya da yok.</summary>
    public const string InvitationInvalid = "invitation.invalid";
    public const string ExpenseSuggestionAlreadyConfirmed = "expense.suggestion_already_confirmed";
    public const string ExpenseCategoryDuplicateName = "expense_category.duplicate_name";
    public const string ExpenseCategoryInUse = "expense_category.in_use";
    public const string ExpenseRecurrencePeriodTaken = "expense.recurrence_period_taken";
    public const string ExpenseSuggestionAlreadySkipped = "expense.suggestion_already_skipped";
    public const string ImportFileRejected = "import.file_rejected";
    public const string CustomerTitleTaken = "customer.title_taken";
}
