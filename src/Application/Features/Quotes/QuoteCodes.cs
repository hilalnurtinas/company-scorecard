using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.Application.Features.Quotes;

/// <summary>
/// İstekteki değişmeyen İngilizce kodlar (sözleşme: <c>contracts/openapi.json</c>) ve alan karşılıkları.
/// Karşılaştırma sıralı (<see cref="StringComparison.Ordinal"/>; tr-TR "I" tuzağı yok).
/// </summary>
public static class QuoteCodes
{
    public const string StatusAll = "all";
    public const string StatusOpen = "open";
    public const string TargetLost = "lost";
    public const string LossReasonOther = "other";

    private static readonly Dictionary<string, QuoteStatus> Statuses = new(StringComparer.Ordinal)
    {
        ["draft"] = QuoteStatus.Draft,
        ["sent"] = QuoteStatus.Sent,
        [TargetLost] = QuoteStatus.Lost,
        ["abandoned"] = QuoteStatus.Abandoned,
    };

    private static readonly Dictionary<string, LossReason> LossReasons = new(StringComparer.Ordinal)
    {
        ["price"] = LossReason.Price,
        ["competitor"] = LossReason.Competitor,
        ["timing"] = LossReason.Timing,
        [LossReasonOther] = LossReason.Other,
    };

    /// <summary>Geçiş hedefi ya da durum kodu; tanımsız kod <c>false</c> (plan R4).</summary>
    public static bool TryParseStatus(string? code, out QuoteStatus status) =>
        Statuses.TryGetValue(code ?? string.Empty, out status);

    public static bool TryParseLossReason(string? code, out LossReason reason) =>
        LossReasons.TryGetValue(code ?? string.Empty, out reason);

    /// <summary>
    /// Liste durum süzgeci (Req 10): boş ya da <c>all</c> → tüm durumlar (<c>null</c>); <c>open</c> →
    /// açık teklifler; tek durum kodu → o durum. Tanımsız kod <c>false</c>.
    /// </summary>
    public static bool TryParseStatusFilter(
        string? code,
        out IReadOnlyCollection<QuoteStatus>? filter
    )
    {
        filter = null;
        if (string.IsNullOrEmpty(code) || string.Equals(code, StatusAll, StringComparison.Ordinal))
        {
            return true;
        }

        if (string.Equals(code, StatusOpen, StringComparison.Ordinal))
        {
            filter = QuoteStatuses.Open;
            return true;
        }

        if (TryParseStatus(code, out var status))
        {
            filter = [status];
            return true;
        }

        return false;
    }
}
