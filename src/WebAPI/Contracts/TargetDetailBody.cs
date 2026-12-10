using System.Text.Json.Serialization;
using CompanyScorecard.Application.Features.Targets;
using CompanyScorecard.Domain.Targets;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>TargetDetail</c> (spec 0015 Req 6, 8, 9): ay ya da çeyrek paneli —
/// mevcut hedef (çeyrekte elle hedef), çeyrekte ay toplamı ve fark, iki yılın gerçekleşmesi, geçmiş dönem
/// işareti, sürüm ve tarihçe (oluş sırasıyla).
/// </summary>
public sealed class TargetDetailBody
{
    public required int Year { get; init; }

    public required TargetScopeName Scope { get; init; }

    /// <summary>Ay 1–12 ya da çeyrek 1–4.</summary>
    public required int Index { get; init; }

    public required bool PastPeriod { get; init; }

    public string? Target { get; init; }

    public string? MonthsTotal { get; init; }

    public string? Difference { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public TargetDifferenceDirectionName DifferenceDirection { get; init; }

    public string? Actual { get; init; }

    public required string PreviousYearActual { get; init; }

    public uint? Version { get; init; }

    public required IReadOnlyList<TargetHistoryEntryBody> History { get; init; }

    public static TargetDetailBody From(TargetDetailResponse detail) =>
        new()
        {
            Year = detail.Year,
            Scope =
                detail.Scope == TargetScope.Month ? TargetScopeName.Month : TargetScopeName.Quarter,
            Index = detail.Index,
            PastPeriod = detail.PastPeriod,
            Target = detail.Target,
            MonthsTotal = detail.MonthsTotal,
            Difference = detail.Difference,
            DifferenceDirection = TargetYearBody.ToName(detail.DifferenceDirection),
            Actual = detail.Actual,
            PreviousYearActual = detail.PreviousYearActual,
            Version = detail.Version,
            History = [.. detail.History.Select(TargetHistoryEntryBody.From)],
        };
}

/// <summary><c>contracts/openapi.json</c> → <c>TargetHistoryEntry</c>: eski ve yeni değer, kim, ne zaman.</summary>
public sealed class TargetHistoryEntryBody
{
    public required TargetHistoryKindName Kind { get; init; }

    /// <summary>Eski değer; konmada yok.</summary>
    public string? Previous { get; init; }

    /// <summary>Yeni değer; kaldırmada yok.</summary>
    public string? Value { get; init; }

    public required bool PastMonthCorrection { get; init; }

    public required string UserName { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }

    public static TargetHistoryEntryBody From(TargetHistoryResponse entry) =>
        new()
        {
            Kind = entry.Kind switch
            {
                TargetChangeKind.Set => TargetHistoryKindName.Set,
                TargetChangeKind.Changed => TargetHistoryKindName.Changed,
                TargetChangeKind.Removed => TargetHistoryKindName.Removed,
                _ => throw new InvalidOperationException("Bilinmeyen tarihçe türü."),
            },
            Previous = entry.Previous,
            Value = entry.Value,
            PastMonthCorrection = entry.PastMonthCorrection,
            UserName = entry.UserName,
            OccurredAt = entry.OccurredAt,
        };
}

/// <summary>Hedef kapsamının dış adı (<c>month</c> · <c>quarter</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TargetScopeName>))]
public enum TargetScopeName
{
    [JsonStringEnumMemberName("month")]
    Month = 1,

    [JsonStringEnumMemberName("quarter")]
    Quarter,
}

/// <summary>Tarihçe satırının dış adı (<c>set</c> · <c>changed</c> · <c>removed</c>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TargetHistoryKindName>))]
public enum TargetHistoryKindName
{
    [JsonStringEnumMemberName("set")]
    Set = 1,

    [JsonStringEnumMemberName("changed")]
    Changed,

    [JsonStringEnumMemberName("removed")]
    Removed,
}
