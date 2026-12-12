using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Expenses.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Expenses;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Expenses.Commands.CreateExpenses;

/// <summary>Aktarılan bir gider (doğrulanmış): tarih, kategori, kuruşlu tutar, normalleşmiş açıklama.</summary>
public sealed record ExpenseDraft(
    DateOnly Date,
    Guid CategoryId,
    decimal Amount,
    string? Description
);

/// <summary>
/// Toplu gider (spec 0023 Req 6; Sahip, Finans). Yalnız Excel aktarımının zinciri içinden gönderilir: alanlar
/// aktarımda doğrulanmıştır. Her gider tekrar kuralına bağlı olmadan yazılır ve olağan "gider eklendi" olayını (geçmiş
/// aya düşüyorsa geçmiş ay işaretiyle, BR-12) alır; açıklama olaya yazılmaz. Tek kayıt. Gider tablosuna yalnız
/// Expenses modülü yazar.
/// </summary>
public sealed record CreateExpensesCommand(IReadOnlyList<ExpenseDraft> Expenses)
    : IRequest<int>,
        ISecuredRequest
{
    public string[] Roles => ExpenseWriters.Roles;
}

public sealed class CreateExpensesCommandHandler(
    ExpenseBusinessRules rules,
    IExpenseRepository expenses,
    IEventLog eventLog,
    TimeProvider timeProvider
) : IRequestHandler<CreateExpensesCommand, int>
{
    public async Task<int> Handle(
        CreateExpensesCommand request,
        CancellationToken cancellationToken
    )
    {
        var (organizationId, userId) = rules.EnsureSession();
        var now = timeProvider.GetUtcNow();
        var today = OrganizationClock.Today(now);
        foreach (var draft in request.Expenses)
        {
            var expense = Expense.Create(
                organizationId,
                draft.Date,
                draft.CategoryId,
                draft.Amount,
                draft.Description,
                null,
                now
            );
            expenses.Add(expense);
            eventLog.Append(EventLogEntry.ExpenseAdded(expense, userId, today, now));
        }

        await expenses.SaveAsync(cancellationToken);
        return request.Expenses.Count;
    }
}
