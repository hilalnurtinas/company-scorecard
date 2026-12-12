using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Common.Errors;

/// <summary>
/// Giderler modülünün 409 durumları (spec 0019 Req 5, 7, 11): değişmeyen kod ve kullanıcıya gösterilen mesaj.
/// Hiçbir şey yazılmaz.
/// </summary>
public sealed class ExpenseConflictException : BusinessException
{
    private ExpenseConflictException(string code, string message)
        : base(message) => Code = code;

    public string Code { get; }

    public const string ConcurrencyMessage =
        "Bu gider siz düzenlerken değişti. Değişiklik kaydedilmedi.";

    public const string RecurrenceConcurrencyMessage =
        "Bu tekrar siz düzenlerken değişti. Değişiklik kaydedilmedi.";

    public const string SuggestionAlreadyConfirmedMessage = "Bu öneri zaten onaylandı.";

    public const string DuplicateCategoryNameMessage = "Bu adla bir kategori zaten var.";

    public const string CategoryInUseMessage = "Bu kategoride gider var; silinemez.";

    public const string RecurrencePeriodTakenMessage =
        "Bu tekrarın o ayda zaten gideri var. Değişiklik kaydedilmedi.";

    public const string SuggestionAlreadySkippedMessage = "Bu öneri zaten atlandı.";

    public static ExpenseConflictException Concurrency() =>
        new(ErrorCodes.ExpenseConcurrencyConflict, ConcurrencyMessage);

    public static ExpenseConflictException RecurrenceConcurrency() =>
        new(ErrorCodes.ExpenseConcurrencyConflict, RecurrenceConcurrencyMessage);

    public static ExpenseConflictException SuggestionAlreadyConfirmed() =>
        new(ErrorCodes.ExpenseSuggestionAlreadyConfirmed, SuggestionAlreadyConfirmedMessage);

    public static ExpenseConflictException DuplicateCategoryName() =>
        new(ErrorCodes.ExpenseCategoryDuplicateName, DuplicateCategoryNameMessage);

    public static ExpenseConflictException RecurrencePeriodTaken() =>
        new(ErrorCodes.ExpenseRecurrencePeriodTaken, RecurrencePeriodTakenMessage);

    public static ExpenseConflictException SuggestionAlreadySkipped() =>
        new(ErrorCodes.ExpenseSuggestionAlreadySkipped, SuggestionAlreadySkippedMessage);

    public static ExpenseConflictException CategoryInUse() =>
        new(ErrorCodes.ExpenseCategoryInUse, CategoryInUseMessage);
}
