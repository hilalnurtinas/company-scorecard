namespace CompanyScorecard.Application.Common.Notifications;

/// <summary>
/// E-postadaki bağlantıların kökü (spec 0038 Req 9, G5): kurum ayarı değil, ortam yapılandırması
/// (<c>WeeklySummary__AppBaseUrl</c>). "Karneyi aç" uygulamanın karnesine (kök), "Bu özeti almak istemiyorum" kapatma
/// sayfasına gider; token adresin fragment'ındadır (sunucu loguna düşmez).
/// </summary>
public sealed record WeeklySummaryLinks(string AppBaseUrl)
{
    public const string UnsubscribePath = "/ozet-kapat";

    private string Root => AppBaseUrl.TrimEnd('/');

    public string Scorecard => Root + "/";

    public string Unsubscribe(string token) => $"{Root}{UnsubscribePath}#{token}";
}
