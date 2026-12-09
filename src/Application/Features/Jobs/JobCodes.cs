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

    private static readonly Dictionary<string, AllocationTemplate> Templates = new(
        StringComparer.Ordinal
    )
    {
        [TemplateOneTime] = AllocationTemplate.OneTime,
        [TemplateEqualInstallments] = AllocationTemplate.EqualInstallments,
    };

    /// <summary>Şablon kodu; tanımsız kod <c>false</c>.</summary>
    public static bool TryParseTemplate(string? code, out AllocationTemplate template) =>
        Templates.TryGetValue(code ?? string.Empty, out template);

    /// <summary>Kuruşlu tam tutar, değişmez kültür, her zaman iki ondalık: <c>416666.83</c>.</summary>
    public static string Amount(decimal value) =>
        value.ToString("0.00", CultureInfo.InvariantCulture);
}
