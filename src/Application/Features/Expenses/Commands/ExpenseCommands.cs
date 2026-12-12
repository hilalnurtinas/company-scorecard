using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Expenses.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Expenses;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Expenses.Commands;

/// <summary>Gider değiştiren komutların rolleri (spec 0019 Req 12): Sahip ve Finans.</summary>
public static class ExpenseWriters
{
    public static readonly string[] Roles = [UserRoleNames.Owner, UserRoleNames.Finance];
}

/// <summary>
/// Gider ekle (spec 0019 Req 4, 6, 9, 10). "Her ay tekrarla" seçiliyse kural da eklenir ve gider kuralın ilk
/// ayının gideridir. Hep-ya-hiç (Req 11): gider, kural ve olaylar tek işlemde. Kurum kimliği taşımaz (yasak 6).
/// </summary>
public sealed record CreateExpenseCommand(
    DateOnly? Date,
    Guid? CategoryId,
    string? Amount,
    string? Description,
    bool RepeatMonthly,
    string? EndPeriod
) : IRequest<ExpenseResponse>, ISecuredRequest
{
    public string[] Roles => ExpenseWriters.Roles;
}

public sealed class CreateExpenseCommandHandler(
    ExpenseBusinessRules rules,
    IExpenseRepository expenses,
    IEventLog eventLog,
    IChainTransaction chain,
    TimeProvider timeProvider
) : IRequestHandler<CreateExpenseCommand, ExpenseResponse>
{
    public async Task<ExpenseResponse> Handle(
        CreateExpenseCommand request,
        CancellationToken cancellationToken
    )
    {
        var (organizationId, userId) = rules.EnsureSession();
        var now = timeProvider.GetUtcNow();
        var today = OrganizationClock.Today(now);
        var errors = new List<(string, string)>();
        Period? endPeriod = null;
        if (request.RepeatMonthly && request.Date is { } first)
        {
            endPeriod = ExpenseBusinessRules.ParseEndPeriod(
                request.EndPeriod,
                Period.FromDate(first),
                today,
                errors
            );
        }

        var fields = ExpenseBusinessRules.EnsureFields(
            request.Date,
            request.CategoryId,
            request.Amount,
            request.Description,
            today,
            errors
        );
        await ExpenseBusinessRules.EnsureCategoryExistsAsync(
            expenses,
            fields.CategoryId,
            cancellationToken
        );

        var id = await chain.ExecuteAsync(
            async token =>
            {
                Guid? recurrenceId = null;
                if (request.RepeatMonthly)
                {
                    var rule = ExpenseRecurrence.Create(
                        organizationId,
                        fields.Date,
                        fields.CategoryId,
                        fields.Amount,
                        fields.Description,
                        endPeriod,
                        now
                    );
                    expenses.Add(rule);
                    eventLog.Append(
                        EventLogEntry.ExpenseRecurrenceChanged(
                            rule,
                            EventLogType.ExpenseRecurrenceAdded,
                            null,
                            userId,
                            now
                        )
                    );
                    recurrenceId = rule.Id;

                    // Kural olayı giderin olayından önce yazılır: aynı kayıtta EF eklemeleri anahtara göre
                    // dizer, olay sırası belirsizleşirdi (Known traps; review round 1 H-1).
                    await expenses.SaveAsync(token);
                }

                var expense = Expense.Create(
                    organizationId,
                    fields.Date,
                    fields.CategoryId,
                    fields.Amount,
                    fields.Description,
                    recurrenceId,
                    now
                );
                expenses.Add(expense);
                eventLog.Append(EventLogEntry.ExpenseAdded(expense, userId, today, now));
                await expenses.SaveAsync(token);
                return expense.Id;
            },
            cancellationToken
        );
        return ExpenseResponses.From(
            ExpenseBusinessRules.EnsureFound(await expenses.GetViewAsync(id, cancellationToken)),
            today
        );
    }
}

/// <summary>Gideri değiştir (spec 0019 Req 4, 9–11): sürüm denetimli; değişiklik yoksa hiçbir şey yazılmaz.</summary>
public sealed record UpdateExpenseCommand(
    Guid Id,
    DateOnly? Date,
    Guid? CategoryId,
    string? Amount,
    string? Description,
    uint Version
) : IRequest<ExpenseResponse>, ISecuredRequest
{
    public string[] Roles => ExpenseWriters.Roles;
}

public sealed class UpdateExpenseCommandHandler(
    ExpenseBusinessRules rules,
    IExpenseRepository expenses,
    IEventLog eventLog,
    IChainTransaction chain,
    TimeProvider timeProvider
) : IRequestHandler<UpdateExpenseCommand, ExpenseResponse>
{
    public async Task<ExpenseResponse> Handle(
        UpdateExpenseCommand request,
        CancellationToken cancellationToken
    )
    {
        var (_, userId) = rules.EnsureSession();
        var now = timeProvider.GetUtcNow();
        var today = OrganizationClock.Today(now);
        var fields = ExpenseBusinessRules.EnsureFields(
            request.Date,
            request.CategoryId,
            request.Amount,
            request.Description,
            today
        );

        await chain.ExecuteAsync(
            async token =>
            {
                var expense = ExpenseBusinessRules.EnsureFound(
                    await expenses.GetForUpdateAsync(request.Id, token)
                );
                await ExpenseBusinessRules.EnsureCategoryExistsAsync(
                    expenses,
                    fields.CategoryId,
                    token
                );
                if (expense.Version != request.Version)
                {
                    throw ExpenseConflictException.Concurrency();
                }

                var change = expense.Change(
                    fields.Date,
                    fields.CategoryId,
                    fields.Amount,
                    fields.Description
                );
                if (change is null)
                {
                    return false;
                }

                eventLog.Append(EventLogEntry.ExpenseChanged(expense, change, userId, today, now));
                try
                {
                    await expenses.SaveAsync(token, (expense, request.Version));
                }
                catch (ExpenseConflictException conflict)
                    when (conflict.Code == ErrorCodes.ExpenseSuggestionAlreadyConfirmed)
                {
                    // Kuraldan gelen gider, kuralın zaten gideri olan bir aya taşındı (review round 1 L-5a).
                    throw ExpenseConflictException.RecurrencePeriodTaken();
                }

                return true;
            },
            cancellationToken
        );
        return ExpenseResponses.From(
            ExpenseBusinessRules.EnsureFound(
                await expenses.GetViewAsync(request.Id, cancellationToken)
            ),
            today
        );
    }
}

/// <summary>Gideri sil (spec 0019 Req 4, 8–11): sürüm denetimli; olay kaydı silinen giderin değerlerini taşır.</summary>
public sealed record DeleteExpenseCommand(Guid Id, uint? Version) : IRequest<bool>, ISecuredRequest
{
    public string[] Roles => ExpenseWriters.Roles;
}

public sealed class DeleteExpenseCommandHandler(
    ExpenseBusinessRules rules,
    IExpenseRepository expenses,
    IEventLog eventLog,
    IChainTransaction chain,
    TimeProvider timeProvider
) : IRequestHandler<DeleteExpenseCommand, bool>
{
    public async Task<bool> Handle(
        DeleteExpenseCommand request,
        CancellationToken cancellationToken
    )
    {
        var (_, userId) = rules.EnsureSession();
        var now = timeProvider.GetUtcNow();
        var today = OrganizationClock.Today(now);
        return await chain.ExecuteAsync(
            async token =>
            {
                var expense = ExpenseBusinessRules.EnsureFound(
                    await expenses.GetForUpdateAsync(request.Id, token)
                );
                var version = request.Version
                    ?? throw new InvalidOperationException("Sürüm doğrulanmadı.");
                if (expense.Version != version)
                {
                    throw ExpenseConflictException.Concurrency();
                }

                eventLog.Append(EventLogEntry.ExpenseDeleted(expense, userId, today, now));
                expenses.Remove(expense);
                await expenses.SaveAsync(token, (expense, version));
                return true;
            },
            cancellationToken
        );
    }
}

/// <summary>
/// Öneriyi onayla (spec 0019 Req 7, 9–11): o ayın gideri kuralın güncel değerleriyle eklenir. Öneri yoksa (kural
/// etkin değil, gelecek ay, atlanmış) 404; zaten onaylandıysa — eşzamanlı ikinci onay dahil (benzersiz indeks) —
/// 409.
/// </summary>
public sealed record ConfirmExpenseSuggestionCommand(Guid RecurrenceId, string? Period)
    : IRequest<ExpenseResponse>,
        ISecuredRequest
{
    public string[] Roles => ExpenseWriters.Roles;
}

public sealed class ConfirmExpenseSuggestionCommandHandler(
    ExpenseBusinessRules rules,
    IExpenseRepository expenses,
    IEventLog eventLog,
    IChainTransaction chain,
    TimeProvider timeProvider
) : IRequestHandler<ConfirmExpenseSuggestionCommand, ExpenseResponse>
{
    public async Task<ExpenseResponse> Handle(
        ConfirmExpenseSuggestionCommand request,
        CancellationToken cancellationToken
    )
    {
        var (organizationId, userId) = rules.EnsureSession();
        var now = timeProvider.GetUtcNow();
        var today = OrganizationClock.Today(now);
        var period = ExpenseBusinessRules.EnsureSelectablePeriod(request.Period, today);
        var id = await chain.ExecuteAsync(
            async token =>
            {
                var rule = await SuggestionGuard.EnsureSuggestedAsync(
                    expenses,
                    request.RecurrenceId,
                    period,
                    today,
                    token
                );
                var expense = Expense.Create(
                    organizationId,
                    rule.DateIn(period),
                    rule.CategoryId,
                    rule.Amount,
                    rule.Description,
                    rule.Id,
                    now
                );
                expenses.Add(expense);
                eventLog.Append(EventLogEntry.ExpenseAdded(expense, userId, today, now));
                await expenses.SaveAsync(token);
                return expense.Id;
            },
            cancellationToken
        );
        return ExpenseResponses.From(
            ExpenseBusinessRules.EnsureFound(await expenses.GetViewAsync(id, cancellationToken)),
            today
        );
    }
}

/// <summary>Öneriyi bu ay atla (spec 0019 Req 7): atlanan ay bir daha önerilmez.</summary>
public sealed record SkipExpenseSuggestionCommand(Guid RecurrenceId, string? Period)
    : IRequest<bool>,
        ISecuredRequest
{
    public string[] Roles => ExpenseWriters.Roles;
}

public sealed class SkipExpenseSuggestionCommandHandler(
    ExpenseBusinessRules rules,
    IExpenseRepository expenses,
    IChainTransaction chain,
    TimeProvider timeProvider
) : IRequestHandler<SkipExpenseSuggestionCommand, bool>
{
    public async Task<bool> Handle(
        SkipExpenseSuggestionCommand request,
        CancellationToken cancellationToken
    )
    {
        var (_, userId) = rules.EnsureSession();
        var now = timeProvider.GetUtcNow();
        var today = OrganizationClock.Today(now);
        var period = ExpenseBusinessRules.EnsureSelectablePeriod(request.Period, today);
        return await chain.ExecuteAsync(
            async token =>
            {
                var rule = await SuggestionGuard.EnsureSuggestedAsync(
                    expenses,
                    request.RecurrenceId,
                    period,
                    today,
                    token
                );
                expenses.Add(ExpenseRecurrenceSkip.Of(rule, period, userId, now));
                try
                {
                    await expenses.SaveAsync(token);
                }
                catch (ExpenseConflictException conflict)
                    when (conflict.Code == ErrorCodes.ExpenseSuggestionAlreadySkipped)
                {
                    // Eşzamanlı ikinci atlama: sonuç aynı, ikinci istek de başarılıdır (review round 1 L-5b).
                }

                return true;
            },
            cancellationToken
        );
    }
}

/// <summary>Onay ve atlamanın ön koşulu: kural var ve bu ay için öneri var (spec 0019 Req 7).</summary>
internal static class SuggestionGuard
{
    public static async Task<ExpenseRecurrence> EnsureSuggestedAsync(
        IExpenseRepository expenses,
        Guid recurrenceId,
        Period period,
        DateOnly today,
        CancellationToken cancellationToken
    )
    {
        var rule = ExpenseBusinessRules.EnsureFound(
            await expenses.GetRecurrenceAsync(recurrenceId, cancellationToken)
        );
        var hasExpense = await expenses.HasExpenseForAsync(rule.Id, period, cancellationToken);
        if (hasExpense)
        {
            throw ExpenseConflictException.SuggestionAlreadyConfirmed();
        }

        var skipped = await expenses.IsSkippedAsync(rule.Id, period, cancellationToken);
        if (!ExpenseSchedule.IsSuggested(rule, period, Period.FromDate(today), hasExpense, skipped))
        {
            throw new NArchitecture.Core.CrossCuttingConcerns.Exception.Types.NotFoundException(
                ExpenseBusinessRules.NotFoundMessage
            );
        }

        return rule;
    }
}

/// <summary>
/// Tekrarı düzenle (spec 0019 Req 8): kategori, tutar, açıklama, bitiş ayı; yalnız onaylanmamış önerilere
/// uygulanır (onaylanmış giderler değişmez). Sürüm denetimli.
/// </summary>
public sealed record UpdateExpenseRecurrenceCommand(
    Guid Id,
    Guid? CategoryId,
    string? Amount,
    string? Description,
    string? EndPeriod,
    uint Version
) : IRequest<ExpenseRecurrenceResponse>, ISecuredRequest
{
    public string[] Roles => ExpenseWriters.Roles;
}

public sealed class UpdateExpenseRecurrenceCommandHandler(
    ExpenseBusinessRules rules,
    IExpenseRepository expenses,
    IEventLog eventLog,
    IChainTransaction chain,
    TimeProvider timeProvider
) : IRequestHandler<UpdateExpenseRecurrenceCommand, ExpenseRecurrenceResponse>
{
    public async Task<ExpenseRecurrenceResponse> Handle(
        UpdateExpenseRecurrenceCommand request,
        CancellationToken cancellationToken
    )
    {
        var (_, userId) = rules.EnsureSession();
        var now = timeProvider.GetUtcNow();
        var today = OrganizationClock.Today(now);
        await chain.ExecuteAsync(
            async token =>
            {
                var rule = ExpenseBusinessRules.EnsureFound(
                    await expenses.GetRecurrenceForUpdateAsync(request.Id, token)
                );
                var errors = new List<(string, string)>();
                var endPeriod = ExpenseBusinessRules.ParseEndPeriod(
                    request.EndPeriod,
                    rule.StartPeriod,
                    today,
                    errors
                );
                // Kuralın tarihi yoktur; tarih alanı bu istekte doğrulanmaz (bugün aralıktadır).
                var fields = ExpenseBusinessRules.EnsureFields(
                    today,
                    request.CategoryId,
                    request.Amount,
                    request.Description,
                    today,
                    errors
                );
                await ExpenseBusinessRules.EnsureCategoryExistsAsync(
                    expenses,
                    fields.CategoryId,
                    token
                );
                if (rule.Version != request.Version)
                {
                    throw ExpenseConflictException.RecurrenceConcurrency();
                }

                var previousAmount = rule.Amount;
                if (!rule.Update(fields.CategoryId, fields.Amount, fields.Description, endPeriod))
                {
                    return false;
                }

                eventLog.Append(
                    EventLogEntry.ExpenseRecurrenceChanged(
                        rule,
                        EventLogType.ExpenseRecurrenceChanged,
                        previousAmount,
                        userId,
                        now
                    )
                );
                await expenses.SaveAsync(token, (rule, request.Version));
                return true;
            },
            cancellationToken
        );
        return await RecurrenceResponse.LoadAsync(expenses, request.Id, cancellationToken);
    }
}

/// <summary>Tekrarı bitir (spec 0019 Req 8): verilen ay son aydır; sonraki aylarda öneri yoktur.</summary>
public sealed record EndExpenseRecurrenceCommand(Guid Id, string? Period, uint Version)
    : IRequest<ExpenseRecurrenceResponse>,
        ISecuredRequest
{
    public string[] Roles => ExpenseWriters.Roles;
}

public sealed class EndExpenseRecurrenceCommandHandler(
    ExpenseBusinessRules rules,
    IExpenseRepository expenses,
    IEventLog eventLog,
    IChainTransaction chain,
    TimeProvider timeProvider
) : IRequestHandler<EndExpenseRecurrenceCommand, ExpenseRecurrenceResponse>
{
    public async Task<ExpenseRecurrenceResponse> Handle(
        EndExpenseRecurrenceCommand request,
        CancellationToken cancellationToken
    )
    {
        var (_, userId) = rules.EnsureSession();
        var now = timeProvider.GetUtcNow();
        var today = OrganizationClock.Today(now);
        await chain.ExecuteAsync(
            async token =>
            {
                var rule = ExpenseBusinessRules.EnsureFound(
                    await expenses.GetRecurrenceForUpdateAsync(request.Id, token)
                );
                var errors = new List<(string, string)>();
                var last = ExpenseBusinessRules.ParseEndPeriod(
                    request.Period,
                    rule.StartPeriod,
                    today,
                    errors
                );
                if (last is null && errors.Count == 0)
                {
                    errors.Add(
                        (
                            ExpenseBusinessRules.PeriodField,
                            ExpenseBusinessRules.PeriodInvalidMessage
                        )
                    );
                }

                ExpenseBusinessRules.ThrowIfAny(errors);
                if (rule.Version != request.Version)
                {
                    throw ExpenseConflictException.RecurrenceConcurrency();
                }

                if (!rule.End(last!.Value))
                {
                    return false;
                }

                eventLog.Append(
                    EventLogEntry.ExpenseRecurrenceChanged(
                        rule,
                        EventLogType.ExpenseRecurrenceEnded,
                        null,
                        userId,
                        now
                    )
                );
                await expenses.SaveAsync(token, (rule, request.Version));
                return true;
            },
            cancellationToken
        );
        return await RecurrenceResponse.LoadAsync(expenses, request.Id, cancellationToken);
    }
}

internal static class RecurrenceResponse
{
    public static async Task<ExpenseRecurrenceResponse> LoadAsync(
        IExpenseRepository expenses,
        Guid id,
        CancellationToken cancellationToken
    )
    {
        var rule = ExpenseBusinessRules.EnsureFound(
            await expenses.GetRecurrenceAsync(id, cancellationToken)
        );
        var name = await expenses.GetCategoryNameAsync(rule.CategoryId, cancellationToken);
        return ExpenseResponses.From(rule, name ?? string.Empty);
    }
}

/// <summary>Kategori ekle (spec 0019 Req 5): ad kurum içinde benzersiz (tr-TR büyük/küçük harf duyarsız).</summary>
public sealed record CreateExpenseCategoryCommand(string? Name)
    : IRequest<ExpenseCategoryResponse>,
        ISecuredRequest
{
    public string[] Roles => ExpenseWriters.Roles;
}

public sealed class CreateExpenseCategoryCommandHandler(
    ExpenseBusinessRules rules,
    IExpenseRepository expenses,
    TimeProvider timeProvider
) : IRequestHandler<CreateExpenseCategoryCommand, ExpenseCategoryResponse>
{
    public async Task<ExpenseCategoryResponse> Handle(
        CreateExpenseCategoryCommand request,
        CancellationToken cancellationToken
    )
    {
        var (organizationId, _) = rules.EnsureSession();
        var name = ExpenseBusinessRules.EnsureCategoryName(request.Name);
        var category = ExpenseCategory.Create(organizationId, name, timeProvider.GetUtcNow());
        expenses.Add(category);
        await expenses.SaveAsync(cancellationToken);
        return ExpenseResponses.From(
            ExpenseBusinessRules.EnsureFound(
                await expenses.GetCategoryUsageAsync(category.Id, cancellationToken)
            )
        );
    }
}

/// <summary>Kategoriyi yeniden adlandır (spec 0019 Req 5): geçmiş giderlerde de yeni ad görünür.</summary>
public sealed record RenameExpenseCategoryCommand(Guid Id, string? Name)
    : IRequest<ExpenseCategoryResponse>,
        ISecuredRequest
{
    public string[] Roles => ExpenseWriters.Roles;
}

public sealed class RenameExpenseCategoryCommandHandler(
    ExpenseBusinessRules rules,
    IExpenseRepository expenses
) : IRequestHandler<RenameExpenseCategoryCommand, ExpenseCategoryResponse>
{
    public async Task<ExpenseCategoryResponse> Handle(
        RenameExpenseCategoryCommand request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var name = ExpenseBusinessRules.EnsureCategoryName(request.Name);
        var category = ExpenseBusinessRules.EnsureFound(
            await expenses.GetCategoryForUpdateAsync(request.Id, cancellationToken)
        );
        category.Rename(name);
        await expenses.SaveAsync(cancellationToken);
        return ExpenseResponses.From(
            ExpenseBusinessRules.EnsureFound(
                await expenses.GetCategoryUsageAsync(category.Id, cancellationToken)
            )
        );
    }
}

/// <summary>Kullanılmayan kategoriyi sil (spec 0019 Req 5): gideri ya da kuralı olan kategori 409.</summary>
public sealed record DeleteExpenseCategoryCommand(Guid Id) : IRequest<bool>, ISecuredRequest
{
    public string[] Roles => ExpenseWriters.Roles;
}

public sealed class DeleteExpenseCategoryCommandHandler(
    ExpenseBusinessRules rules,
    IExpenseRepository expenses
) : IRequestHandler<DeleteExpenseCategoryCommand, bool>
{
    public async Task<bool> Handle(
        DeleteExpenseCategoryCommand request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var usage = ExpenseBusinessRules.EnsureFound(
            await expenses.GetCategoryUsageAsync(request.Id, cancellationToken)
        );
        if (usage.ExpenseCount > 0 || usage.RecurrenceCount > 0)
        {
            throw ExpenseConflictException.CategoryInUse();
        }

        var category = ExpenseBusinessRules.EnsureFound(
            await expenses.GetCategoryForUpdateAsync(request.Id, cancellationToken)
        );
        expenses.Remove(category);
        await expenses.SaveAsync(cancellationToken);
        return true;
    }
}
