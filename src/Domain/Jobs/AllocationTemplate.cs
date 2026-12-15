namespace CompanyScorecard.Domain.Jobs;

/// <summary>
/// Dağıtım şablonu (spec 0011 Req 4; spec 0032 Req 1; spec 0033): tek seferlik, N eşit aylık taksit, aylık
/// tekrarlı (bitişli; geçerli tutar aylık bedeldir), elle (dönem ve tutar kullanıcıdan) ya da süresiz aylık
/// tekrarlı (kayan 12 aylık plan, BR-14). Veritabanında enum adı dize olarak saklanır. 1'den başlar (0 "yok"
/// demektir).
/// </summary>
public enum AllocationTemplate
{
    OneTime = 1,
    EqualInstallments = 2,
    Recurring = 3,
    Manual = 4,

    /// <summary>Süresiz aylık tekrarlı (spec 0033): plan ay geçtikçe uzar; sözleşme tutarı planlanan tutardır.</summary>
    RecurringOpenEnded = 5,
}

/// <summary>
/// İş durumu (BR-5): AKTİF → TAMAMLANDI | İPTAL (spec 0031); TAMAMLANDI ve İPTAL son durumdur, geri alınmaz.
/// </summary>
public enum JobStatus
{
    Active = 1,
    Completed = 2,
    Cancelled = 3,
}

/// <summary>
/// Gelir planı satırının saklanan durumu (BR-7): BEKLİYOR → TAHSİL EDİLDİ (spec 0012). GECİKTİ saklanmaz;
/// <see cref="RevenueLineState"/> ile hesaplanır.
/// </summary>
public enum RevenueLineStatus
{
    Pending = 1,
    Collected = 2,
}
