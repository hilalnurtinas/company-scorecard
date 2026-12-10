using System.Globalization;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.Application.Features.Collections;

/// <summary>
/// İstekteki değişmeyen İngilizce süzgeç kodları (sözleşme: <c>contracts/openapi.json</c>), istekteki
/// tr-TR tutarın okunması, yanıttaki tutarın değişmez kültürde yazımı, mesajlardaki Türkçe tutar ve
/// tarih biçimi. Kod karşılaştırması sıralıdır (<see cref="StringComparison.Ordinal"/>).
/// </summary>
public static class CollectionCodes
{
    public const string FilterOpen = "open";
    public const string FilterOverdue = "overdue";
    public const string FilterCollected = "collected";
    public const string FilterAll = "all";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    private static readonly Dictionary<string, RevenueLineFilter> Filters = new(
        StringComparer.Ordinal
    )
    {
        [FilterOpen] = RevenueLineFilter.Open,
        [FilterOverdue] = RevenueLineFilter.Overdue,
        [FilterCollected] = RevenueLineFilter.Collected,
        [FilterAll] = RevenueLineFilter.All,
    };

    /// <summary>Süzgeç kodu; boş ya da yok → <see cref="RevenueLineFilter.Open"/> (varsayılan).</summary>
    public static bool TryParseFilter(string? code, out RevenueLineFilter filter)
    {
        if (string.IsNullOrEmpty(code))
        {
            filter = RevenueLineFilter.Open;
            return true;
        }

        return Filters.TryGetValue(code, out filter);
    }

    /// <summary>
    /// İstekteki tr-TR tutar (<c>250.000,00</c>; review round 1 F-1): biçim teklif tutarıyla aynı kuralla
    /// okunur (<see cref="QuoteAmount.TryParse"/>: nokta yalnız üçlü binlik ayraç, ondalık virgül). Biçim
    /// doğruysa sayısal kural dışı değer de (0, eksi, ikiden fazla ondalık, üst sınır) okunur; sınır
    /// mesajlarını satıra göre <see cref="Rules.CollectionBusinessRules.EnsureCollection"/> verir. Ondalık
    /// basamak sayısı korunur (<c>100,000</c> → ölçek 3). Boş ya da biçim dışı → <c>false</c>.
    /// </summary>
    public static bool TryParseAmount(string? text, out decimal amount)
    {
        if (QuoteAmount.TryParse(text, out var parsed, out var error))
        {
            amount = parsed.Value;
            return true;
        }

        amount = 0;
        if (error is null or QuoteAmountError.Empty or QuoteAmountError.Format)
        {
            return false;
        }

        // Biçim doğrulandı: binlik noktalar atılır, ondalık virgül noktaya çevrilir (yalnız biçim dönüşümü).
        var invariant = text!
            .Trim()
            .Replace(".", string.Empty, StringComparison.Ordinal)
            .Replace(',', '.');
        if (
            !decimal.TryParse(
                invariant,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                Invariant,
                out amount
            )
        )
        {
            // decimal'e sığmayan tutar: her satır tutarının üstünde (ya da eksi işaretliyse altında).
            amount = invariant.StartsWith('-') ? decimal.MinValue : decimal.MaxValue;
        }

        return true;
    }

    /// <summary>Kuruşlu tam tutar, değişmez kültür, her zaman iki ondalık: <c>416666.83</c>.</summary>
    public static string Amount(decimal value) => value.ToString("0.00", Invariant);

    /// <summary>Kuruşsuz tutar, <see cref="MidpointRounding.AwayFromZero"/>: <c>416667</c>.</summary>
    public static string Whole(decimal value) =>
        Math.Round(value, 0, MidpointRounding.AwayFromZero).ToString("0", Invariant);

    /// <summary>Mesajlardaki sembollü, kuruşlu tutar: <c>₺416.666,83</c>.</summary>
    public static string Lira(decimal value) => "₺" + value.ToString("#,##0.00", Turkish);

    /// <summary>Mesajlardaki tarih: <c>05.11.2026</c>.</summary>
    public static string Date(DateOnly value) => value.ToString("dd.MM.yyyy", Invariant);
}
