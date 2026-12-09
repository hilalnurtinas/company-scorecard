namespace CompanyScorecard.Domain.Jobs;

/// <summary>
/// Dağıtım şablonu (spec 0011 Req 4): tek seferlik ya da N eşit aylık taksit. Aylık tekrarlı ve elle
/// şablon sonraki spec'tedir. 1'den başlar (0 "yok" demektir).
/// </summary>
public enum AllocationTemplate
{
    OneTime = 1,
    EqualInstallments = 2,
}

/// <summary>İş durumu (BR-5); bu spec'te yalnız AKTİF (geçişler sonraki spec'te).</summary>
public enum JobStatus
{
    Active = 1,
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
