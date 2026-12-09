using System.Globalization;
using CompanyScorecard.Application.Common.Persistence;

namespace CompanyScorecard.Application.Features.Collections;

/// <summary>
/// İstekteki değişmeyen İngilizce süzgeç kodları (sözleşme: <c>contracts/openapi.json</c>), tutarın
/// değişmez kültürde okunması ve yazımı, mesajlardaki Türkçe tutar ve tarih biçimi. Kod karşılaştırması
/// sıralıdır (<see cref="StringComparison.Ordinal"/>).
/// </summary>
public static class CollectionCodes
{
    public const string FilterOpen = "open";
    public const string FilterOverdue = "overdue";
    public const string FilterCollected = "collected";
    public const string FilterAll = "all";

    /// <summary>Tutar metninin üst sınırı (ayrıştırma maliyetini sınırlar).</summary>
    public const int AmountMaxLength = 40;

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
    /// Değişmez kültürde tutar (<c>250000.00</c>, <c>-5</c>, <c>0.005</c>): isteğe bağlı işaret, rakamlar,
    /// isteğe bağlı nokta ve ondalıklar; binlik ayraç yok. Ondalık basamak sayısı korunur (kural
    /// denetimi için).
    /// </summary>
    public static bool TryParseAmount(string? text, out decimal amount)
    {
        amount = 0;
        var trimmed = text?.Trim() ?? string.Empty;
        return trimmed.Length is > 0 and <= AmountMaxLength
            && decimal.TryParse(
                trimmed,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                Invariant,
                out amount
            );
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
