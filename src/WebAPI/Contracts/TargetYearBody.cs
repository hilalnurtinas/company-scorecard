using System.Text.Json.Serialization;
using CompanyScorecard.Application.Features.Targets;
using CompanyScorecard.Domain.Targets;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>TargetYear</c> (spec 0015 Req 1–5): 12 ay, 4 çeyrek, yıl; hedef, roll-up,
/// fark ve gerçekleşme sunucuda hesaplanır, önyüz yalnız biçimlendirir (yasak 7). Tutarlar kuruşsuz, değişmez
/// kültür; yok olan alan yazılmaz.
/// </summary>
public sealed class TargetYearBody
{
    public required int Year { get; init; }

    /// <summary>Geçen, bu ve gelecek yıl.</summary>
    public required IReadOnlyList<int> SelectableYears { get; init; }

    public required bool HasAnyTarget { get; init; }

    public required IReadOnlyList<TargetMonthBody> Months { get; init; }

    public required IReadOnlyList<TargetQuarterBody> Quarters { get; init; }

    public required TargetTotalBody Total { get; init; }

    public static TargetYearBody From(TargetYearResponse year) =>
        new()
        {
            Year = year.Year,
            SelectableYears = year.SelectableYears,
            HasAnyTarget = year.HasAnyTarget,
            Months = [.. year.Months.Select(TargetMonthBody.From)],
            Quarters = [.. year.Quarters.Select(TargetQuarterBody.From)],
            Total = new TargetTotalBody
            {
                Target = year.Total.Target,
                Actual = year.Total.Actual,
                PreviousYearActual = year.Total.PreviousYearActual,
            },
        };

    /// <summary>Boş yön (0) yazılmaz (Known traps: <c>Nullable&lt;enum&gt;</c> sözleşmeyi karşılamaz).</summary>
    internal static TargetDifferenceDirectionName ToName(TargetDifferenceDirection? direction) =>
        direction switch
        {
            TargetDifferenceDirection.Lower => TargetDifferenceDirectionName.Lower,
            TargetDifferenceDirection.Higher => TargetDifferenceDirectionName.Higher,
            _ => default,
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>TargetMonth</c>.</summary>
public sealed class TargetMonthBody
{
    public required int Month { get; init; }

    /// <summary>YYYY-AA</summary>
    public required string Period { get; init; }

    public string? Target { get; init; }

    /// <summary>Seçili yılın gerçekleşmesi; bu aydan sonraki aylarda yok.</summary>
    public string? Actual { get; init; }

    public required string PreviousYearActual { get; init; }

    /// <summary>Hedef kaydı varsa iyimser kilit sürümü.</summary>
    public uint? Version { get; init; }

    public static TargetMonthBody From(TargetMonthResponse month) =>
        new()
        {
            Month = month.Month,
            Period = month.Period,
            Target = month.Target,
            Actual = month.Actual,
            PreviousYearActual = month.PreviousYearActual,
            Version = month.Version,
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>TargetQuarter</c>.</summary>
public sealed class TargetQuarterBody
{
    public required int Quarter { get; init; }

    /// <summary>Elle hedef varsa o, yoksa ay toplamı.</summary>
    public string? Target { get; init; }

    public string? MonthsTotal { get; init; }

    public string? ManualTarget { get; init; }

    /// <summary>Elle hedef ile ay toplamı farkının mutlak değeri.</summary>
    public string? Difference { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public TargetDifferenceDirectionName DifferenceDirection { get; init; }

    public string? Actual { get; init; }

    public required string PreviousYearActual { get; init; }

    /// <summary>Elle çeyrek hedefi kaydı varsa sürüm.</summary>
    public uint? Version { get; init; }

    public static TargetQuarterBody From(TargetQuarterResponse quarter) =>
        new()
        {
            Quarter = quarter.Quarter,
            Target = quarter.Target,
            MonthsTotal = quarter.MonthsTotal,
            ManualTarget = quarter.ManualTarget,
            Difference = quarter.Difference,
            DifferenceDirection = TargetYearBody.ToName(quarter.DifferenceDirection),
            Actual = quarter.Actual,
            PreviousYearActual = quarter.PreviousYearActual,
            Version = quarter.Version,
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>TargetTotal</c>: yıl hedefi 12 ay hedefinin toplamıdır.</summary>
public sealed class TargetTotalBody
{
    public string? Target { get; init; }

    public string? Actual { get; init; }

    public required string PreviousYearActual { get; init; }
}

/// <summary>Ay toplamının elle hedefe göre yönü (<c>lower</c> · <c>higher</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TargetDifferenceDirectionName>))]
public enum TargetDifferenceDirectionName
{
    [JsonStringEnumMemberName("lower")]
    Lower = 1,

    [JsonStringEnumMemberName("higher")]
    Higher,
}
