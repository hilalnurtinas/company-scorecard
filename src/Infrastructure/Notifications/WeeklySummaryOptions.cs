using System.ComponentModel.DataAnnotations;

namespace CompanyScorecard.Infrastructure.Notifications;

/// <summary>
/// Haftalık özetin ortam yapılandırması (spec 0038 G5, plan R7). <see cref="TokenKey"/> sırdır: repoda değil, ortam
/// değişkeni (<c>WeeklySummary__TokenKey</c>) ya da user-secrets; yoksa uygulama başlamaz (ValidateOnStart).
/// </summary>
public sealed class WeeklySummaryOptions
{
    public const string SectionName = "WeeklySummary";
    public const int MinimumTokenKeyLength = 32;

    /// <summary>Kapatma bağlantısını imzalayan HMAC-SHA256 anahtarı.</summary>
    [Required]
    [MinLength(MinimumTokenKeyLength)]
    public string TokenKey { get; set; } = string.Empty;

    /// <summary>Uygulamanın kök adresi: "Karneyi aç" ve kapatma sayfası bağlantıları.</summary>
    [Required]
    [Url]
    public string AppBaseUrl { get; set; } = string.Empty;

    /// <summary>Gönderen: <c>Şirket Karnesi &lt;ozet@…&gt;</c>.</summary>
    [Required]
    public string From { get; set; } = string.Empty;

    /// <summary>Zamanlayıcı (dakikada bir); testlerde kapalıdır (testler komutu doğrudan çağırır).</summary>
    public bool SchedulerEnabled { get; set; } = true;
}
