namespace CompanyScorecard.Application.Common.Errors;

/// <summary>
/// Toplu müşteri yazımında unvan dizini çakıştı (spec 0021 Req 9; eşzamanlı istek): hiçbir kart yazılmadı.
/// Aktarım bunu yakalar ve dosyayı yeniden doğrulayarak çakışan satırları bildirir.
/// </summary>
public sealed class CustomerTitleTakenException : Exception
{
    public CustomerTitleTakenException()
        : base("Bir unvan aktarım sırasında başka bir kartla çakıştı.") { }
}
