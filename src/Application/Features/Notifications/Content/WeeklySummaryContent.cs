using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Notifications;

namespace CompanyScorecard.Application.Features.Notifications.Content;

/// <summary>
/// Bir kurumun o haftaki özetinin değerleri (spec 0038 Req 4–8): hazırlama anında karne okuma modelinden hesaplanır,
/// saklanmaz (G4). Tutarlar kuruşlu; gösterimde kuruşsuza yuvarlanır (BR-15). Alıcıya özel hiçbir şey taşımaz (alıcının
/// adresi ve kapatma bağlantısı yalnız iletide).
/// </summary>
public sealed record WeeklySummaryContent(
    string OrganizationName,
    SummaryWeek Week,
    DateTimeOffset PreparedAt,
    WeeklySummaryTarget Target,
    decimal PipelineTotal,
    int PipelineCount,
    decimal Income,
    decimal Expense,
    WeeklySummaryOverdue Overdue,
    WeeklySummaryMovement Movement,
    WeeklySummaryClosing? PreviousMonth
)
{
    /// <summary>08:00 dışında hazırlanan e-posta hazırlama saatini yazar (Req 4).</summary>
    public bool OnTime => SummaryWeek.IsOnTime(PreparedAt);

    public decimal Net => Income - Expense;
}

/// <summary>Bu ay hedef → gerçekleşme: hedef yoksa oran da yok; oran aşağı yuvarlanır (BR-17).</summary>
public sealed record WeeklySummaryTarget(
    Period Month,
    decimal Actual,
    decimal? Target,
    int? Percent
);

/// <summary>Geciken tahsilat kartı ve en eski satırlar (en çok 5) ile kalan satır sayısı.</summary>
public sealed record WeeklySummaryOverdue(
    decimal Total,
    int Count,
    IReadOnlyList<WeeklySummaryOverdueLine> Oldest
)
{
    public int More => Math.Max(0, Count - Oldest.Count);

    public int? OldestDays => Oldest.Count == 0 ? null : Oldest[0].Days;
}

public sealed record WeeklySummaryOverdueLine(
    string JobNumber,
    string CustomerTitle,
    Period Period,
    decimal Amount,
    int Days
);

/// <summary>Geçen hafta: tahsilat toplamı ve sayısı, kazanılan teklifler, açılan teklifsiz işler.</summary>
public sealed record WeeklySummaryMovement(
    decimal CollectedTotal,
    int CollectedCount,
    int WonCount,
    decimal WonTotal,
    int DirectJobCount
)
{
    public bool IsEmpty => CollectedCount == 0 && WonCount == 0 && DirectJobCount == 0;
}

/// <summary>Ayın ilk haftasında geçen ayın kapanışı (Req 8): hedef yoksa yalnız gerçekleşme.</summary>
public sealed record WeeklySummaryClosing(
    Period Month,
    decimal Actual,
    decimal? Target,
    int? Percent
);
