namespace CompanyScorecard.Domain.Quotes;

/// <summary>
/// Teklif durumu (BR-1). Spec 0007 GÖNDERİLDİ, KAYBEDİLDİ ve VAZGEÇİLDİ'yi, spec 0009 REVİZYONDA'yı,
/// spec 0011 KAZANILDI'yı ekler (son durum; açık değildir).
/// </summary>
public enum QuoteStatus
{
    Draft = 1,
    Sent = 2,
    Lost = 3,
    Abandoned = 4,
    Revised = 5,
    Won = 6,
}

/// <summary>Durum kümeleri (spec 0007, Req 9, 10; spec 0009 CB-2).</summary>
public static class QuoteStatuses
{
    /// <summary>
    /// Açık teklifler: GÖNDERİLDİ ve REVİZYONDA. Özet kartlar, yaş ve "Açık" süzgeci bu kümeyi
    /// kullanır.
    /// </summary>
    public static readonly QuoteStatus[] Open = [QuoteStatus.Sent, QuoteStatus.Revised];

    /// <summary>Son durumlar: buradan geçiş yoktur (BR-1; KAZANILDI spec 0011).</summary>
    public static readonly QuoteStatus[] Closed =
    [
        QuoteStatus.Lost,
        QuoteStatus.Abandoned,
        QuoteStatus.Won,
    ];

    public static bool IsOpen(QuoteStatus status) => Array.IndexOf(Open, status) >= 0;
}
