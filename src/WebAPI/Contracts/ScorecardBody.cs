using System.Text.Json.Serialization;
using CompanyScorecard.Application.Features.Scorecard.Queries.GetScorecard;
using CompanyScorecard.Domain.Scorecard;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>Scorecard</c> (spec 0016): kartlar, son 6 ay ve ileri 3 ay; değerler,
/// oran ve farklar sunucuda hesaplanır, önyüz yalnız biçimlendirir (yasak 7). Tutarlar kuruşsuz
/// (<c>AwayFromZero</c>), değişmez kültür; yok olan alan yazılmaz. Gider tarafı spec 0020.
/// </summary>
public sealed class ScorecardBody
{
    /// <summary>Bu ay, YYYY-AA (kurumun saat dilimi).</summary>
    public required string Month { get; init; }

    public required bool IsEmpty { get; init; }

    public required ScorecardTargetCardBody Target { get; init; }

    public required ScorecardPipelineCardBody Pipeline { get; init; }

    public required ScorecardIncomeCardBody Income { get; init; }

    public required ScorecardOverdueCardBody Overdue { get; init; }

    /// <summary>Bu ay dahil son 6 ay, eskiden yeniye.</summary>
    public required IReadOnlyList<ScorecardMonthBody> Months { get; init; }

    /// <summary>Bu aydan sonraki 3 ay.</summary>
    public required IReadOnlyList<ScorecardProjectionMonthBody> Projection { get; init; }

    /// <summary>Bu ayın gider dağılımı, tutara göre büyükten küçüğe (spec 0020 CB-2).</summary>
    public required IReadOnlyList<ScorecardExpenseShareBody> Expenses { get; init; }

    public static ScorecardBody From(ScorecardResponse scorecard) =>
        new()
        {
            Month = scorecard.Month,
            IsEmpty = scorecard.IsEmpty,
            Target = new ScorecardTargetCardBody
            {
                ActualWhole = scorecard.Target.ActualWhole,
                TargetWhole = scorecard.Target.TargetWhole,
                Percent = scorecard.Target.Percent,
                RemainingWhole = scorecard.Target.RemainingWhole,
                ExceededWhole = scorecard.Target.ExceededWhole,
            },
            Pipeline = new ScorecardPipelineCardBody
            {
                OpenTotalWhole = scorecard.Pipeline.OpenTotalWhole,
                OpenCount = scorecard.Pipeline.OpenCount,
                AverageAgeDays = scorecard.Pipeline.AverageAgeDays,
            },
            Income = new ScorecardIncomeCardBody
            {
                IncomeWhole = scorecard.Income.IncomeWhole,
                ExpenseWhole = scorecard.Income.ExpenseWhole,
                NetWhole = scorecard.Income.NetWhole,
                HasExpenses = scorecard.Income.HasExpenses,
            },
            Overdue = new ScorecardOverdueCardBody
            {
                OverdueWhole = scorecard.Overdue.OverdueWhole,
                OverdueCount = scorecard.Overdue.OverdueCount,
            },
            Months =
            [
                .. scorecard.Months.Select(m => new ScorecardMonthBody
                {
                    Period = m.Period,
                    TargetWhole = m.TargetWhole,
                    ActualWhole = m.ActualWhole,
                    PastMonthChanged = m.PastMonthChanged,
                }),
            ],
            Projection =
            [
                .. scorecard.Projection.Select(p => new ScorecardProjectionMonthBody
                {
                    Period = p.Period,
                    TargetWhole = p.TargetWhole,
                    PlannedWhole = p.PlannedWhole,
                    DifferenceWhole = p.DifferenceWhole,
                    DifferenceDirection = ToName(p.DifferenceDirection),
                    PlannedExpenseWhole = p.PlannedExpenseWhole,
                    NetWhole = p.NetWhole,
                }),
            ],
            Expenses =
            [
                .. scorecard.Expenses.Select(e => new ScorecardExpenseShareBody
                {
                    CategoryId = e.CategoryId,
                    CategoryName = e.CategoryName,
                    AmountWhole = e.AmountWhole,
                    SharePercent = e.SharePercent,
                }),
            ],
        };

    /// <summary>Boş yön (0) yazılmaz (Known traps: <c>Nullable&lt;enum&gt;</c> sözleşmeyi karşılamaz).</summary>
    private static ScorecardDifferenceDirectionName ToName(
        ScorecardDifferenceDirection? direction
    ) =>
        direction switch
        {
            ScorecardDifferenceDirection.Short => ScorecardDifferenceDirectionName.Short,
            ScorecardDifferenceDirection.Over => ScorecardDifferenceDirectionName.Over,
            ScorecardDifferenceDirection.Equal => ScorecardDifferenceDirectionName.Equal,
            _ => default,
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>ScorecardTargetCard</c> (Req 2).</summary>
public sealed class ScorecardTargetCardBody
{
    /// <summary>Bu ayın gerçekleşmesi (nakit esası, BR-9).</summary>
    public required string ActualWhole { get; init; }

    /// <summary>Bu ayın ay hedefi; yoksa yok.</summary>
    public string? TargetWhole { get; init; }

    /// <summary>Gerçekleşme ÷ hedef × 100, aşağı yuvarlanmış; hedef yoksa yok.</summary>
    public int? Percent { get; init; }

    /// <summary>Hedef − gerçekleşme (hedef tutmadıysa).</summary>
    public string? RemainingWhole { get; init; }

    /// <summary>Gerçekleşme − hedef (hedef aşıldıysa).</summary>
    public string? ExceededWhole { get; init; }
}

/// <summary><c>contracts/openapi.json</c> → <c>ScorecardPipelineCard</c> (Req 3).</summary>
public sealed class ScorecardPipelineCardBody
{
    public required string OpenTotalWhole { get; init; }

    public required int OpenCount { get; init; }

    /// <summary>Açık teklif yoksa yok.</summary>
    public int? AverageAgeDays { get; init; }
}

/// <summary><c>contracts/openapi.json</c> → <c>ScorecardIncomeCard</c> (spec 0020 CB-1).</summary>
public sealed class ScorecardIncomeCardBody
{
    public required string IncomeWhole { get; init; }

    /// <summary>Bu ay girilmiş giderlerin toplamı (öneriler girmez).</summary>
    public required string ExpenseWhole { get; init; }

    /// <summary>Gelir − gider; negatifse <c>-</c> önekli.</summary>
    public required string NetWhole { get; init; }

    public required bool HasExpenses { get; init; }
}

/// <summary><c>contracts/openapi.json</c> → <c>ScorecardExpenseShare</c> (spec 0020 CB-2).</summary>
public sealed class ScorecardExpenseShareBody
{
    public required Guid CategoryId { get; init; }

    public required string CategoryName { get; init; }

    public required string AmountWhole { get; init; }

    /// <summary>Pay, aşağı yuvarlanmış.</summary>
    public required int SharePercent { get; init; }
}

/// <summary><c>contracts/openapi.json</c> → <c>ScorecardOverdueCard</c> (Req 5).</summary>
public sealed class ScorecardOverdueCardBody
{
    public required string OverdueWhole { get; init; }

    public required int OverdueCount { get; init; }
}

/// <summary><c>contracts/openapi.json</c> → <c>ScorecardMonth</c> (Req 7, 8).</summary>
public sealed class ScorecardMonthBody
{
    /// <summary>YYYY-AA</summary>
    public required string Period { get; init; }

    /// <summary>Ay hedefi; yoksa yok.</summary>
    public string? TargetWhole { get; init; }

    public required string ActualWhole { get; init; }

    public required bool PastMonthChanged { get; init; }
}

/// <summary><c>contracts/openapi.json</c> → <c>ScorecardProjectionMonth</c> (Req 9).</summary>
public sealed class ScorecardProjectionMonthBody
{
    /// <summary>YYYY-AA</summary>
    public required string Period { get; init; }

    /// <summary>Ay hedefi; yoksa yok.</summary>
    public string? TargetWhole { get; init; }

    public required string PlannedWhole { get; init; }

    /// <summary>|planlı gelir − hedef|; hedef yoksa yok (eşitse 0).</summary>
    public string? DifferenceWhole { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ScorecardDifferenceDirectionName DifferenceDirection { get; init; }

    /// <summary>Girilmiş giderler + gidere dönmemiş etkin tekrar kuralları (spec 0020 CB-3).</summary>
    public required string PlannedExpenseWhole { get; init; }

    /// <summary>Planlı gelir − planlı gider; negatifse <c>-</c> önekli.</summary>
    public required string NetWhole { get; init; }
}

/// <summary>Planlı gelirin hedefe göre yönü (<c>short</c> · <c>over</c> · <c>equal</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ScorecardDifferenceDirectionName>))]
public enum ScorecardDifferenceDirectionName
{
    [JsonStringEnumMemberName("short")]
    Short = 1,

    [JsonStringEnumMemberName("over")]
    Over,

    [JsonStringEnumMemberName("equal")]
    Equal,
}
