using System.Globalization;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Scorecard.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Expenses;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Scorecard;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Scorecard.Queries.GetScorecard;

/// <summary>
/// Karne (dört rol, salt okunur; spec 0016): dört kahraman kart, son 6 ay ve ileri 3 ay. "Bu ay" kurumun
/// takvimine göredir. Değerler yalnız <see cref="IScorecardReadModel"/>'den okunur — kart tanımları sahibi
/// modülün okumasıdır (plan R1) — ve <see cref="ScorecardMath"/> ile hesaplanır; oran ve farklar sunucudadır
/// (yasak 7). Hiçbir şey yazılmaz ve saklanmaz (değişmez 4, yasak 4). Kurum kimliği taşımaz (yasak 6).
/// </summary>
public sealed record GetScorecardQuery : IRequest<ScorecardResponse>, ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

public sealed class GetScorecardQueryHandler(
    ScorecardBusinessRules rules,
    IScorecardReadModel readModel,
    TimeProvider timeProvider
) : IRequestHandler<GetScorecardQuery, ScorecardResponse>
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public async Task<ScorecardResponse> Handle(
        GetScorecardQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var today = OrganizationClock.Today(timeProvider);
        var window = ScorecardMath.Window(today);
        var thisMonth = window.ThisMonth;
        var firstMonth = window.Months[0];
        var lastProjected = window.Projection[^1];

        // Okumalar aynı bağlamda sırayla (bağlam eşzamanlı kullanılamaz).
        var open = await readModel.GetOpenQuotesAsync(cancellationToken);
        var summary = await readModel.GetCollectionSummaryAsync(thisMonth, cancellationToken);
        var months = await readModel.GetMonthsAsync(firstMonth, lastProjected, cancellationToken);
        var pending = await readModel.GetPendingTotalsAsync(
            window.Projection[0],
            lastProjected,
            cancellationToken
        );
        var changed = await readModel.GetPastMonthChangedPeriodsAsync(
            firstMonth,
            thisMonth,
            cancellationToken
        );
        var hasAnyData = await readModel.HasAnyDataAsync(cancellationToken);

        // Gider tarafı (spec 0020): bu ay girilmiş giderler; ileri 3 ay için girilmiş giderler ve henüz gidere
        // dönmemiş tekrar kuralları (ExpenseSchedule.Planned — Giderler ekranındaki öneriyle aynı süzgeç).
        var thisMonthExpenses = await readModel.GetExpenseMonthAsync(thisMonth, cancellationToken);
        var plannedExpenses = new Dictionary<Period, decimal>();
        foreach (var period in window.Projection)
        {
            var data = await readModel.GetExpenseMonthAsync(period, cancellationToken);
            plannedExpenses[period] =
                data.Expenses.Sum(e => e.Amount)
                + ExpenseSchedule
                    .Planned(
                        period,
                        data.Recurrences,
                        data.RecurrencesWithExpense,
                        data.SkippedRecurrences
                    )
                    .Sum(r => r.Amount);
        }
        var expenseSummary = ExpenseSummary.Of(
            thisMonthExpenses.Expenses.Select(e => (e.CategoryId, e.Amount))
        );
        var categoryNames = thisMonthExpenses.Categories.ToDictionary(c => c.Id, c => c.Name);

        // Bu ayın gerçekleşmesi İş ve Gelir Planı özetinin bu ay tahsil edilen tutarıdır (spec 0012 Req 4).
        var actual = summary.CollectedTotal;
        var monthTarget = TargetOf(months, thisMonth);
        var progress = ScorecardMath.Progress(actual, monthTarget);
        var openTotal = open.Sum(q => q.Amount);

        return new ScorecardResponse(
            thisMonth.ToString(),
            !hasAnyData,
            new ScorecardTargetResponse(
                Whole(actual),
                WholeOrNull(monthTarget),
                progress.Percent,
                WholeOrNull(progress.Remaining),
                WholeOrNull(progress.Exceeded)
            ),
            new ScorecardPipelineResponse(
                Whole(openTotal),
                open.Count,
                QuoteAge.AverageDays(open.Select(q => q.SentDate), today)
            ),
            new ScorecardIncomeResponse(
                Whole(actual),
                Whole(expenseSummary.Total),
                Whole(actual - expenseSummary.Total),
                thisMonthExpenses.Expenses.Count > 0
            ),
            new ScorecardOverdueResponse(Whole(summary.OverdueTotal), summary.OverdueCount),
            [
                .. window.Months.Select(period => new ScorecardMonthResponse(
                    period.ToString(),
                    WholeOrNull(TargetOf(months, period)),
                    Whole(months.Actuals.GetValueOrDefault(period)),
                    changed.Contains(period)
                )),
            ],
            [
                .. window.Projection.Select(period =>
                {
                    var target = TargetOf(months, period);
                    var planned = pending.GetValueOrDefault(period);
                    var difference = ScorecardMath.Difference(planned, target);
                    var plannedExpense = plannedExpenses[period];
                    return new ScorecardProjectionResponse(
                        period.ToString(),
                        WholeOrNull(target),
                        Whole(planned),
                        WholeOrNull(difference?.Amount),
                        difference?.Direction,
                        Whole(plannedExpense),
                        Whole(planned - plannedExpense)
                    );
                }),
            ],
            [
                .. expenseSummary.ByCategory.Select(c => new ScorecardExpenseShareResponse(
                    c.CategoryId,
                    categoryNames.GetValueOrDefault(c.CategoryId, string.Empty),
                    Whole(c.Amount),
                    c.SharePercent
                )),
            ]
        );
    }

    private static decimal? TargetOf(ScorecardMonthsData months, Period period) =>
        months.Targets.TryGetValue(period, out var target) ? target : null;

    /// <summary>Kuruşsuz tutar (<see cref="MidpointRounding.AwayFromZero"/>), değişmez kültür: <c>450000</c>.</summary>
    private static string Whole(decimal value) =>
        ScorecardMath.Whole(value).ToString("0", Invariant);

    private static string? WholeOrNull(decimal? value) => value is { } v ? Whole(v) : null;
}

/// <summary>Karne; tutarlar kuruşsuz, değişmez kültür; yok olan değer <c>null</c>.</summary>
public sealed record ScorecardResponse(
    string Month,
    bool IsEmpty,
    ScorecardTargetResponse Target,
    ScorecardPipelineResponse Pipeline,
    ScorecardIncomeResponse Income,
    ScorecardOverdueResponse Overdue,
    IReadOnlyList<ScorecardMonthResponse> Months,
    IReadOnlyList<ScorecardProjectionResponse> Projection,
    IReadOnlyList<ScorecardExpenseShareResponse> Expenses
);

/// <summary>Hedef → gerçekleşme kartı (bu ay; Req 2).</summary>
public sealed record ScorecardTargetResponse(
    string ActualWhole,
    string? TargetWhole,
    int? Percent,
    string? RemainingWhole,
    string? ExceededWhole
);

/// <summary>Açık teklif hattı kartı (Req 3).</summary>
public sealed record ScorecardPipelineResponse(
    string OpenTotalWhole,
    int OpenCount,
    int? AverageAgeDays
);

/// <summary>Bu ay gelir − gider kartı (spec 0020 CB-1): gelir, girilmiş giderler ve net (negatif olabilir).</summary>
public sealed record ScorecardIncomeResponse(
    string IncomeWhole,
    string ExpenseWhole,
    string NetWhole,
    bool HasExpenses
);

/// <summary>Bu ayın gider dağılımında bir kategori (spec 0020 CB-2): tutar ve aşağı yuvarlanmış pay.</summary>
public sealed record ScorecardExpenseShareResponse(
    Guid CategoryId,
    string CategoryName,
    string AmountWhole,
    int SharePercent
);

/// <summary>Geciken tahsilat kartı (Req 5).</summary>
public sealed record ScorecardOverdueResponse(string OverdueWhole, int OverdueCount);

/// <summary>Grafikteki ay (Req 7, 8).</summary>
public sealed record ScorecardMonthResponse(
    string Period,
    string? TargetWhole,
    string ActualWhole,
    bool PastMonthChanged
);

/// <summary>Projeksiyondaki ay (Req 9).</summary>
public sealed record ScorecardProjectionResponse(
    string Period,
    string? TargetWhole,
    string PlannedWhole,
    string? DifferenceWhole,
    ScorecardDifferenceDirection? DifferenceDirection,
    string PlannedExpenseWhole,
    string NetWhole
);
