using System.Globalization;
using CompanyScorecard.Domain.Jobs;

namespace CompanyScorecard.Application.Features.Jobs;

/// <summary>
/// İstekteki değişmeyen İngilizce şablon kodları (sözleşme: <c>contracts/openapi.json</c>) ve tutarın
/// değişmez kültürde yazımı. Karşılaştırma sıralı (<see cref="StringComparison.Ordinal"/>).
/// </summary>
public static class JobCodes
{
    public const string TemplateOneTime = "one_time";
    public const string TemplateEqualInstallments = "equal_installments";
    public const string TemplateRecurring = "recurring";
    public const string TemplateManual = "manual";
    public const string TemplateRecurringOpenEnded = "recurring_open_ended";

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    private static readonly Dictionary<string, AllocationTemplate> Templates = new(
        StringComparer.Ordinal
    )
    {
        [TemplateOneTime] = AllocationTemplate.OneTime,
        [TemplateEqualInstallments] = AllocationTemplate.EqualInstallments,
        [TemplateRecurring] = AllocationTemplate.Recurring,
        [TemplateManual] = AllocationTemplate.Manual,
        [TemplateRecurringOpenEnded] = AllocationTemplate.RecurringOpenEnded,
    };

    /// <summary>Şablon kodu; tanımsız kod <c>false</c>.</summary>
    public static bool TryParseTemplate(string? code, out AllocationTemplate template) =>
        Templates.TryGetValue(code ?? string.Empty, out template);

    /// <summary>Elle şablon kodu mu (sıralı karşılaştırma).</summary>
    public static bool IsManual(string? code) =>
        string.Equals(code, TemplateManual, StringComparison.Ordinal);

    /// <summary>Kuruşlu tam tutar, değişmez kültür, her zaman iki ondalık: <c>416666.83</c>.</summary>
    public static string Amount(decimal value) =>
        value.ToString("0.00", CultureInfo.InvariantCulture);

    private static readonly string[] MonthNames =
    [
        "Ocak",
        "Şubat",
        "Mart",
        "Nisan",
        "Mayıs",
        "Haziran",
        "Temmuz",
        "Ağustos",
        "Eylül",
        "Ekim",
        "Kasım",
        "Aralık",
    ];

    /// <summary>Mesaj içi dönem gösterimi (spec 0034 Req 2): Türkçe ay adı ve yıl, <c>Kasım 2026</c>.</summary>
    public static string MonthLabel(Domain.Common.Period period) =>
        $"{MonthNames[period.Month - 1]} {period.Year.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Mesaj içi gösterim: tr-TR, bin ayraçlı, kuruşlu, <c>₺</c> önde: <c>₺500.000,20</c>.</summary>
    public static string Display(decimal value) => "₺" + value.ToString("N2", Turkish);
}

/// <summary>
/// Elle şablonun istekteki satırı (spec 0032 Req 4, 5): dönem <c>YYYY-AA</c> (boş: "Dönem seçin."), tutar
/// formun tr-TR biçimi (<c>375.000,15</c>). Ayrıştırma ve mesajlar <c>JobBusinessRules</c>'tadır.
/// </summary>
public sealed record ManualLineRequest(string? Period, string? Amount);
