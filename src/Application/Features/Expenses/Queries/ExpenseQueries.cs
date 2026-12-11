using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Expenses.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Expenses.Queries;

/// <summary>
/// Ayın giderleri, önerileri, toplamı ve kategori özeti (dört rol; spec 0019 Req 1–3, 7). Ay yoksa bu ay
/// (kurumun takvimi); seçilebilir aralık dışı 404. Toplamlar ve paylar sunucuda hesaplanır (yasak 7).
/// </summary>
public sealed record GetExpenseMonthQuery(string? Period)
    : IRequest<ExpenseMonthResponse>,
        ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

public sealed class GetExpenseMonthQueryHandler(
    ExpenseBusinessRules rules,
    IExpenseRepository expenses,
    TimeProvider timeProvider
) : IRequestHandler<GetExpenseMonthQuery, ExpenseMonthResponse>
{
    public async Task<ExpenseMonthResponse> Handle(
        GetExpenseMonthQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var today = OrganizationClock.Today(timeProvider);
        var period = string.IsNullOrWhiteSpace(request.Period)
            ? Period.FromDate(today)
            : ExpenseBusinessRules.EnsureSelectablePeriod(request.Period, today);
        var data = await expenses.GetMonthAsync(period, cancellationToken);
        return ExpenseResponses.Month(period, today, data);
    }
}

/// <summary>Tekrarlı gider kuralı (dört rol; spec 0019 Req 8).</summary>
public sealed record GetExpenseRecurrenceQuery(Guid Id)
    : IRequest<ExpenseRecurrenceResponse>,
        ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

public sealed class GetExpenseRecurrenceQueryHandler(
    ExpenseBusinessRules rules,
    IExpenseRepository expenses
) : IRequestHandler<GetExpenseRecurrenceQuery, ExpenseRecurrenceResponse>
{
    public async Task<ExpenseRecurrenceResponse> Handle(
        GetExpenseRecurrenceQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var rule = ExpenseBusinessRules.EnsureFound(
            await expenses.GetRecurrenceAsync(request.Id, cancellationToken)
        );
        var name = await expenses.GetCategoryNameAsync(rule.CategoryId, cancellationToken);
        return ExpenseResponses.From(rule, name ?? string.Empty);
    }
}

/// <summary>Kurumun kategorileri ve kullanım sayıları (dört rol; spec 0019 Req 5).</summary>
public sealed record GetExpenseCategoriesQuery
    : IRequest<IReadOnlyList<ExpenseCategoryResponse>>,
        ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

public sealed class GetExpenseCategoriesQueryHandler(
    ExpenseBusinessRules rules,
    IExpenseRepository expenses
) : IRequestHandler<GetExpenseCategoriesQuery, IReadOnlyList<ExpenseCategoryResponse>>
{
    public async Task<IReadOnlyList<ExpenseCategoryResponse>> Handle(
        GetExpenseCategoriesQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        return
        [
            .. (await expenses.ListCategoriesAsync(cancellationToken)).Select(
                ExpenseResponses.From
            ),
        ];
    }
}
