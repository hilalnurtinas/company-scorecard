using System.Globalization;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Targets.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Targets;

namespace CompanyScorecard.Application.Features.Targets;

/// <summary>
/// Hedef tablosu ve paneli (spec 0015 Req 2–6, 8): hedefler, roll-up ve gerçekleşme sunucuda hesaplanır
/// (yasak 7; değişmez 4 — saklanmaz). Roll-up <see cref="TargetRollup"/>'tadır. Gerçekleşme: seçili yılda bu
/// aydan sonraki aylar gösterilmez (gelecek yıl seçiliyse hiçbiri); diğer aylar tutar (yoksa 0); önceki yıl her
/// ay tutar. Çeyrek ve yıl gerçekleşmesi gösterilen ayların kuruşlu toplamıdır. Tutarlar kuruşsuz
/// (<see cref="MidpointRounding.AwayFromZero"/>), değişmez kültürde yazılır.
/// </summary>
public static class TargetSheet
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static TargetYearResponse Year(int year, TargetYearData data, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(data);
        var cells = Cells.From(year, data, today);
        var rollup = TargetRollup.Calculate(cells.MonthTargets, cells.ManualTargets);
        var months = Enumerable
            .Range(1, 12)
            .Select(m => new TargetMonthResponse(
                m,
                new Period(year, m).ToString(),
                Whole(cells.MonthTargets[m - 1]),
                Whole(cells.Actual[m - 1]),
                Whole(cells.PreviousActual[m - 1])!,
                cells.MonthVersions[m - 1]
            ))
            .ToList();
        var quarters = rollup
            .Quarters.Select(q => new TargetQuarterResponse(
                q.Quarter,
                Whole(q.Target),
                Whole(q.MonthsTotal),
                Whole(q.Manual),
                Whole(q.Difference),
                q.Direction,
                Whole(TargetRollup.Sum(cells.QuarterOf(cells.Actual, q.Quarter))),
                Whole(TargetRollup.Sum(cells.QuarterOf(cells.PreviousActual, q.Quarter)))!,
                cells.QuarterVersions[q.Quarter - 1]
            ))
            .ToList();
        return new TargetYearResponse(
            year,
            TargetBusinessRules.SelectableYears(today),
            cells.MonthTargets.Any(v => v is not null)
                || cells.ManualTargets.Any(v => v is not null),
            months,
            quarters,
            new TargetTotalResponse(
                Whole(rollup.Year),
                Whole(TargetRollup.Sum(cells.Actual)),
                Whole(TargetRollup.Sum(cells.PreviousActual))!
            )
        );
    }

    /// <summary>Ay ya da çeyrek paneli: yıl tablosundaki satır, geçmiş dönem işareti ve tarihçe.</summary>
    public static async Task<TargetDetailResponse> DetailAsync(
        ITargetRepository targets,
        int year,
        TargetScope scope,
        int index,
        DateOnly today,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(targets);
        var data = await targets.GetYearAsync(year, cancellationToken);
        var sheet = Year(year, data, today);
        var record = data.Targets.SingleOrDefault(t => t.Scope == scope && t.Index == index);
        var history = record is null
            ? []
            : (await targets.ListHistoryAsync(record.Id, cancellationToken))
                .Select(h => new TargetHistoryResponse(
                    h.PreviousAmount is null ? TargetChangeKind.Set
                        : h.Amount is null ? TargetChangeKind.Removed
                        : TargetChangeKind.Changed,
                    Whole(h.PreviousAmount),
                    Whole(h.Amount),
                    h.PastMonthCorrection,
                    h.UserName,
                    h.ChangedAt
                ))
                .ToList();
        var pastPeriod = Target.IsPastPeriod(year, scope, index, today);
        if (scope == TargetScope.Month)
        {
            var month = sheet.Months[index - 1];
            return new TargetDetailResponse(
                year,
                scope,
                index,
                pastPeriod,
                month.Target,
                null,
                null,
                null,
                month.Actual,
                month.PreviousYearActual,
                month.Version,
                history
            );
        }

        var quarter = sheet.Quarters[index - 1];
        return new TargetDetailResponse(
            year,
            scope,
            index,
            pastPeriod,
            quarter.ManualTarget,
            quarter.MonthsTotal,
            quarter.Difference,
            quarter.DifferenceDirection,
            quarter.Actual,
            quarter.PreviousYearActual,
            quarter.Version,
            history
        );
    }

    /// <summary>Kuruşsuz tutar, değişmez kültür: <c>450000</c>; yoksa <c>null</c>.</summary>
    public static string? Whole(decimal? value) =>
        value is { } v
            ? Math.Round(v, 0, MidpointRounding.AwayFromZero).ToString("0", Invariant)
            : null;

    /// <summary>Yılın hücreleri: ay ve elle çeyrek hedefleri, sürümler, gösterilen gerçekleşmeler.</summary>
    private sealed record Cells(
        decimal?[] MonthTargets,
        decimal?[] ManualTargets,
        uint?[] MonthVersions,
        uint?[] QuarterVersions,
        decimal?[] Actual,
        decimal?[] PreviousActual
    )
    {
        public static Cells From(int year, TargetYearData data, DateOnly today)
        {
            var cells = new Cells(
                new decimal?[12],
                new decimal?[Target.QuarterCount],
                new uint?[12],
                new uint?[Target.QuarterCount],
                new decimal?[12],
                new decimal?[12]
            );
            foreach (var target in data.Targets)
            {
                var (amounts, versions) =
                    target.Scope == TargetScope.Month
                        ? (cells.MonthTargets, cells.MonthVersions)
                        : (cells.ManualTargets, cells.QuarterVersions);
                amounts[target.Index - 1] = target.Amount;
                versions[target.Index - 1] = target.Version;
            }

            var thisMonth = Period.FromDate(today);
            for (var m = 1; m <= 12; m++)
            {
                cells.PreviousActual[m - 1] = ActualOf(data, year - 1, m);
                cells.Actual[m - 1] =
                    new Period(year, m) <= thisMonth ? ActualOf(data, year, m) : null;
            }

            return cells;
        }

        public IEnumerable<decimal?> QuarterOf(decimal?[] months, int quarter) =>
            months.Skip((quarter - 1) * Target.MonthsPerQuarter).Take(Target.MonthsPerQuarter);

        private static decimal ActualOf(TargetYearData data, int year, int month) =>
            data.Actuals.Where(a => a.Year == year && a.Month == month).Sum(a => a.Total);
    }
}

/// <summary>Yılın hedef tablosu; tutarlar kuruşsuz, değişmez kültür.</summary>
public sealed record TargetYearResponse(
    int Year,
    IReadOnlyList<int> SelectableYears,
    bool HasAnyTarget,
    IReadOnlyList<TargetMonthResponse> Months,
    IReadOnlyList<TargetQuarterResponse> Quarters,
    TargetTotalResponse Total
);

public sealed record TargetMonthResponse(
    int Month,
    string Period,
    string? Target,
    string? Actual,
    string PreviousYearActual,
    uint? Version
);

public sealed record TargetQuarterResponse(
    int Quarter,
    string? Target,
    string? MonthsTotal,
    string? ManualTarget,
    string? Difference,
    TargetDifferenceDirection? DifferenceDirection,
    string? Actual,
    string PreviousYearActual,
    uint? Version
);

public sealed record TargetTotalResponse(string? Target, string? Actual, string PreviousYearActual);

/// <summary>Panel: ayda ay hedefi, çeyrekte elle hedef (<see cref="Target"/>) ve ay toplamı ile fark.</summary>
public sealed record TargetDetailResponse(
    int Year,
    TargetScope Scope,
    int Index,
    bool PastPeriod,
    string? Target,
    string? MonthsTotal,
    string? Difference,
    TargetDifferenceDirection? DifferenceDirection,
    string? Actual,
    string PreviousYearActual,
    uint? Version,
    IReadOnlyList<TargetHistoryResponse> History
);

public sealed record TargetHistoryResponse(
    TargetChangeKind Kind,
    string? Previous,
    string? Value,
    bool PastMonthCorrection,
    string UserName,
    DateTimeOffset OccurredAt
);
