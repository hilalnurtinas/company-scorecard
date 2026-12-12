using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Expenses;

namespace CompanyScorecard.Application.Common.Persistence;

/// <summary>Bir giderin okunan hâli (kategori adıyla).</summary>
public sealed record ExpenseView(
    Guid Id,
    DateOnly Date,
    Period Period,
    Guid CategoryId,
    string CategoryName,
    decimal Amount,
    string? Description,
    Guid? RecurrenceId,
    uint Version
);

/// <summary>Kategori ve kullanım sayıları (silinebilir mi; spec 0019 Req 5).</summary>
public sealed record ExpenseCategoryUsage(
    Guid Id,
    string Name,
    int ExpenseCount,
    int RecurrenceCount
);

/// <summary>Bir ayın okuması: giderler, öneri girdileri ve kategoriler (spec 0019 Req 2, 3, 7).</summary>
public sealed record ExpenseMonthData(
    IReadOnlyList<ExpenseView> Expenses,
    IReadOnlyList<ExpenseRecurrence> Recurrences,
    IReadOnlySet<Guid> RecurrencesWithExpense,
    IReadOnlySet<Guid> SkippedRecurrences,
    IReadOnlyList<(Guid Id, string Name)> Categories
);

/// <summary>Olası tekrar anahtarı: tarih, kategori, tutar, normalleşmiş açıklama (yoksa boş).</summary>
public sealed record ExpenseDuplicateKey(
    DateOnly Date,
    Guid CategoryId,
    decimal Amount,
    string Description
);

/// <summary>
/// Giderler (Expenses; spec 0019). Her sorgu kiracı filtresinden geçer; ham SQL yok. Yazmalar açık bir zincir
/// transaction'ına katılır; sürüm uyuşmazlığı, aynı kuralın aynı aya ikinci gideri ve kategori adı çakışması
/// <see cref="Errors.ExpenseConflictException"/> olur.
/// </summary>
public interface IExpenseRepository
{
    Task<ExpenseMonthData> GetMonthAsync(Period period, CancellationToken cancellationToken);

    /// <summary>Kurumun kategorileri: normalleşmiş ad (<c>ExpenseCategoryName.Normalized</c>) → kimlik ve ad (spec 0023 Req 4).</summary>
    Task<IReadOnlyDictionary<string, (Guid Id, string Name)>> ListCategoryIndexAsync(
        CancellationToken cancellationToken
    );

    /// <summary>Olası tekrar anahtarları (spec 0023 Req 5): kurumun bütün giderlerinden tarih, kategori, tutar, normalleşmiş açıklama.</summary>
    Task<IReadOnlySet<ExpenseDuplicateKey>> ListDuplicateKeysAsync(
        CancellationToken cancellationToken
    );

    Task<ExpenseView?> GetViewAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<ExpenseCategoryUsage>> ListCategoriesAsync(
        CancellationToken cancellationToken
    );

    Task<ExpenseCategoryUsage?> GetCategoryUsageAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> CategoryExistsAsync(Guid id, CancellationToken cancellationToken);

    Task<string?> GetCategoryNameAsync(Guid id, CancellationToken cancellationToken);

    Task<ExpenseCategory?> GetCategoryForUpdateAsync(Guid id, CancellationToken cancellationToken);

    Task<Expense?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken);

    Task<ExpenseRecurrence?> GetRecurrenceAsync(Guid id, CancellationToken cancellationToken);

    Task<ExpenseRecurrence?> GetRecurrenceForUpdateAsync(
        Guid id,
        CancellationToken cancellationToken
    );

    Task<bool> HasExpenseForAsync(
        Guid recurrenceId,
        Period period,
        CancellationToken cancellationToken
    );

    Task<bool> IsSkippedAsync(
        Guid recurrenceId,
        Period period,
        CancellationToken cancellationToken
    );

    void Add(Expense expense);

    void Add(ExpenseRecurrence recurrence);

    void Add(ExpenseRecurrenceSkip skip);

    void Add(ExpenseCategory category);

    void Remove(Expense expense);

    void Remove(ExpenseCategory category);

    /// <summary>
    /// Kaydeder. <paramref name="expectedVersions"/>: değiştirilen giderin ya da kuralın, isteğin taşıdığı sürümü
    /// (iyimser kilit; plan R5).
    /// </summary>
    Task SaveAsync(
        CancellationToken cancellationToken,
        params (object Entity, uint Version)[] expectedVersions
    );
}
