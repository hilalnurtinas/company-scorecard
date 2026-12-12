using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Expenses.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Expenses;
using CompanyScorecard.Persistence.Configurations;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;
using Npgsql;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>
/// Giderler (spec 0019). Her sorgu kiracı filtresinden geçer; filtre atlanmaz, ham SQL yok. Ay okuması
/// <c>(organization_id, period)</c> indeksindedir; öneri girdileri (kurallar, o ayın kural giderleri, atlamalar)
/// ayrı küçük sorgulardır (plan R10). Kayıt hataları: <c>xmin</c> uyuşmazlığı → eşzamanlılık; aynı kuralın aynı
/// ayına ikinci gider ya da ikinci atlama (23505) → öneri zaten onaylandı; kategori adı (23505) → aynı ad;
/// kullanılan kategoriyi silme (23503) → kullanımda. Açık bir zincir transaction'ı varsa ona katılır.
/// </summary>
internal sealed class ExpenseRepository(ScorecardDbContext dbContext) : IExpenseRepository
{
    public async Task<ExpenseMonthData> GetMonthAsync(
        Period period,
        CancellationToken cancellationToken
    )
    {
        var expenses = await Views(dbContext.Expenses.AsNoTracking().Where(e => e.Period == period))
            .ToListAsync(cancellationToken);
        var recurrences = await dbContext
            .ExpenseRecurrences.AsNoTracking()
            .Where(r => r.StartPeriod <= period && (r.EndPeriod == null || r.EndPeriod >= period))
            .ToListAsync(cancellationToken);
        var withExpense = expenses
            .Where(e => e.RecurrenceId != null)
            .Select(e => e.RecurrenceId!.Value)
            .ToHashSet();
        var skipped = (
            await dbContext
                .ExpenseRecurrenceSkips.AsNoTracking()
                .Where(s => s.Period == period)
                .Select(s => s.RecurrenceId)
                .ToListAsync(cancellationToken)
        ).ToHashSet();
        var categories = (
            await dbContext
                .ExpenseCategories.AsNoTracking()
                .OrderBy(c => c.CreatedAt)
                .ThenBy(c => c.Name)
                .Select(c => new { c.Id, c.Name })
                .ToListAsync(cancellationToken)
        )
            .Select(c => (c.Id, c.Name))
            .ToList();
        return new ExpenseMonthData(expenses, recurrences, withExpense, skipped, categories);
    }

    public async Task<IReadOnlyDictionary<string, (Guid Id, string Name)>> ListCategoryIndexAsync(
        CancellationToken cancellationToken
    ) =>
        (
            await dbContext
                .ExpenseCategories.AsNoTracking()
                .Select(c => new
                {
                    c.NormalizedName,
                    c.Id,
                    c.Name,
                })
                .ToListAsync(cancellationToken)
        ).ToDictionary(c => c.NormalizedName, c => (c.Id, c.Name), StringComparer.Ordinal);

    public async Task<IReadOnlySet<ExpenseDuplicateKey>> ListDuplicateKeysAsync(
        CancellationToken cancellationToken
    ) =>
        (
            await dbContext
                .Expenses.AsNoTracking()
                .Select(e => new
                {
                    e.Date,
                    e.CategoryId,
                    e.Amount,
                    e.Description,
                })
                .ToListAsync(cancellationToken)
        )
            .Select(e => new ExpenseDuplicateKey(
                e.Date,
                e.CategoryId,
                e.Amount,
                ExpenseDescription.Normalize(e.Description) ?? string.Empty
            ))
            .ToHashSet();

    public Task<ExpenseView?> GetViewAsync(Guid id, CancellationToken cancellationToken) =>
        Views(dbContext.Expenses.AsNoTracking().Where(e => e.Id == id))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<ExpenseCategoryUsage>> ListCategoriesAsync(
        CancellationToken cancellationToken
    ) => await Usages(dbContext.ExpenseCategories.AsNoTracking()).ToListAsync(cancellationToken);

    public Task<ExpenseCategoryUsage?> GetCategoryUsageAsync(
        Guid id,
        CancellationToken cancellationToken
    ) =>
        Usages(dbContext.ExpenseCategories.AsNoTracking().Where(c => c.Id == id))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<bool> CategoryExistsAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.ExpenseCategories.AnyAsync(c => c.Id == id, cancellationToken);

    public Task<string?> GetCategoryNameAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext
            .ExpenseCategories.AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => c.Name)
            .SingleOrDefaultAsync(cancellationToken);

    public Task<ExpenseCategory?> GetCategoryForUpdateAsync(
        Guid id,
        CancellationToken cancellationToken
    ) => dbContext.ExpenseCategories.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<Expense?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Expenses.SingleOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<ExpenseRecurrence?> GetRecurrenceAsync(
        Guid id,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .ExpenseRecurrences.AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<ExpenseRecurrence?> GetRecurrenceForUpdateAsync(
        Guid id,
        CancellationToken cancellationToken
    ) => dbContext.ExpenseRecurrences.SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<bool> HasExpenseForAsync(
        Guid recurrenceId,
        Period period,
        CancellationToken cancellationToken
    ) =>
        dbContext.Expenses.AnyAsync(
            e => e.RecurrenceId == recurrenceId && e.Period == period,
            cancellationToken
        );

    public Task<bool> IsSkippedAsync(
        Guid recurrenceId,
        Period period,
        CancellationToken cancellationToken
    ) =>
        dbContext.ExpenseRecurrenceSkips.AnyAsync(
            s => s.RecurrenceId == recurrenceId && s.Period == period,
            cancellationToken
        );

    public void Add(Expense expense) => dbContext.Expenses.Add(expense);

    public void Add(ExpenseRecurrence recurrence) => dbContext.ExpenseRecurrences.Add(recurrence);

    public void Add(ExpenseRecurrenceSkip skip) => dbContext.ExpenseRecurrenceSkips.Add(skip);

    public void Add(ExpenseCategory category) => dbContext.ExpenseCategories.Add(category);

    public void Remove(Expense expense) => dbContext.Expenses.Remove(expense);

    public void Remove(ExpenseCategory category) => dbContext.ExpenseCategories.Remove(category);

    public async Task SaveAsync(
        CancellationToken cancellationToken,
        params (object Entity, uint Version)[] expectedVersions
    )
    {
        foreach (var (entity, version) in expectedVersions)
        {
            dbContext.Entry(entity).Property(nameof(Expense.Version)).OriginalValue = version;
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw exception.Entries.Any(e => e.Entity is ExpenseRecurrence)
                ? ExpenseConflictException.RecurrenceConcurrency()
                : ExpenseConflictException.Concurrency();
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException postgres)
        {
            throw postgres switch
            {
                {
                    SqlState: PostgresErrorCodes.UniqueViolation,
                    ConstraintName: ExpenseConfiguration.RecurrencePeriodIndexName,
                } => ExpenseConflictException.SuggestionAlreadyConfirmed(),
                {
                    SqlState: PostgresErrorCodes.UniqueViolation,
                    ConstraintName: ExpenseRecurrenceSkipConfiguration.RecurrencePeriodIndexName,
                } => ExpenseConflictException.SuggestionAlreadySkipped(),
                {
                    SqlState: PostgresErrorCodes.UniqueViolation,
                    ConstraintName: ExpenseCategoryConfiguration.NameIndexName,
                } => ExpenseConflictException.DuplicateCategoryName(),
                { SqlState: PostgresErrorCodes.ForeignKeyViolation }
                    when exception.Entries.Any(e => e.Entity is ExpenseCategory) =>
                    ExpenseConflictException.CategoryInUse(),
                // Kategori bu arada silindi (gider ya da kural eklerken; review round 1 L-9): 404.
                {
                    SqlState: PostgresErrorCodes.ForeignKeyViolation,
                    ConstraintName: ExpenseConfiguration.CategoryForeignKeyName
                        or ExpenseRecurrenceConfiguration.CategoryForeignKeyName,
                } when !exception.Entries.Any(e => e.Entity is ExpenseCategory) =>
                    new NotFoundException(ExpenseBusinessRules.NotFoundMessage),
                _ => exception,
            };
        }
    }

    private IQueryable<ExpenseView> Views(IQueryable<Expense> expenses) =>
        from expense in expenses
        join category in dbContext.ExpenseCategories.AsNoTracking()
            on expense.CategoryId equals category.Id
        orderby expense.Date, expense.CreatedAt
        select new ExpenseView(
            expense.Id,
            expense.Date,
            expense.Period,
            expense.CategoryId,
            category.Name,
            expense.Amount,
            expense.Description,
            expense.RecurrenceId,
            expense.Version
        );

    private IQueryable<ExpenseCategoryUsage> Usages(IQueryable<ExpenseCategory> categories) =>
        categories
            .OrderBy(c => c.CreatedAt)
            .ThenBy(c => c.Name)
            .Select(c => new ExpenseCategoryUsage(
                c.Id,
                c.Name,
                dbContext.Expenses.Count(e => e.CategoryId == c.Id),
                dbContext.ExpenseRecurrences.Count(r => r.CategoryId == c.Id)
            ));
}
