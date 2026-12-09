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
    public const string TargetRevised = "revised";
    public const string StatusWon = "won";
    public const string LossReasonOther = "other";

    private static readonly Dictionary<string, QuoteStatus> Statuses = new(StringComparer.Ordinal)
    {
        ["draft"] = QuoteStatus.Draft,
        ["sent"] = QuoteStatus.Sent,
        [TargetRevised] = QuoteStatus.Revised,
        [TargetLost] = QuoteStatus.Lost,
        ["abandoned"] = QuoteStatus.Abandoned,
        [StatusWon] = QuoteStatus.Won,
    };

    private static readonly Dictionary<string, LossReason> LossReasons = new(StringComparer.Ordinal)
    {
        ["price"] = LossReason.Price,
        ["competitor"] = LossReason.Competitor,
        ["timing"] = LossReason.Timing,
        [LossReasonOther] = LossReason.Other,
    };

    /// <summary>
    /// Geçiş hedefi ya da durum kodu; tanımsız kod <c>false</c> (plan R4). <c>won</c> durum kodudur ama
    /// geçiş ucunda hedef olamaz (spec 0011 plan R4: <c>QuoteBusinessRules.EnsureTransitionAllowed</c>).
    /// </summary>
    public static bool TryParseStatus(string? code, out QuoteStatus status) =>
        Statuses.TryGetValue(code ?? string.Empty, out status);

    public static bool TryParseLossReason(string? code, out LossReason reason) =>
        LossReasons.TryGetValue(code ?? string.Empty, out reason);

    /// <summary>
    /// Liste durum süzgeci (Req 10): boş ya da <c>all</c> → tüm durumlar (<c>null</c>); <c>open</c> →
    /// açık teklifler (REVİZYONDA dahil); tek durum kodu → o durum. Tanımsız kod <c>false</c>.
    /// <c>revised</c> ayrı bir süzgeç seçeneği değildir (spec 0008 plan R5, spec 0009 PB-3): REVİZYONDA
    /// teklifler "Açık" ve "Tümü"de görünür. <c>won</c> yalnız kazanılmışları süzer (spec 0011 Req 14).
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

        if (TryParseStatus(code, out var status) && status != QuoteStatus.Revised)
        {
            filter = [status];
            return true;
        }

        return false;
    }
}
