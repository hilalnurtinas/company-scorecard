namespace CompanyScorecard.Application.Common.Errors;

/// <summary>ProblemDetails <c>code</c> alanının değişmeyen İngilizce değerleri.</summary>
public static class ErrorCodes
{
    public const string InvalidCredentials = "auth.invalid_credentials";
    public const string Unauthenticated = "auth.unauthenticated";

    /// <summary>Oturum sürümü değişti ya da erişim kapandı (spec 0024 Req 8).</summary>
    public const string SessionExpired = "auth.session_expired";
    public const string Forbidden = "auth.forbidden";
    public const string ValidationFailed = "request.validation_failed";
    public const string NotFound = "resource.not_found";
    public const string BusinessRule = "business.rule_violation";
    public const string ServerError = "server.error";
    public const string CustomerDuplicateTitle = "customer.duplicate_title";
    public const string CustomerConcurrencyConflict = "customer.concurrency_conflict";
    public const string QuoteConcurrencyConflict = "quote.concurrency_conflict";
    public const string QuoteInvalidTransition = "quote.invalid_transition";
    public const string QuoteNotEditable = "quote.not_editable";
    public const string RevenueLineConcurrencyConflict = "revenue_line.concurrency_conflict";
    public const string RevenueLineAlreadyCollected = "revenue_line.already_collected";
    public const string RevenueLineNotCollected = "revenue_line.not_collected";
    public const string TargetConcurrencyConflict = "target.concurrency_conflict";
    public const string ExpenseConcurrencyConflict = "expense.concurrency_conflict";
    public const string ExpenseSuggestionAlreadyConfirmed = "expense.suggestion_already_confirmed";
    public const string ExpenseCategoryDuplicateName = "expense_category.duplicate_name";
    public const string ExpenseCategoryInUse = "expense_category.in_use";
    public const string ExpenseRecurrencePeriodTaken = "expense.recurrence_period_taken";
    public const string ExpenseSuggestionAlreadySkipped = "expense.suggestion_already_skipped";
    public const string ImportFileRejected = "import.file_rejected";
    public const string CustomerTitleTaken = "customer.title_taken";
}
