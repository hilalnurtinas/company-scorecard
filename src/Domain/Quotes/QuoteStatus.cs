namespace CompanyScorecard.Domain.Quotes;

/// <summary>
/// Teklif durumu (BR-1). Spec 0007 GÖNDERİLDİ, KAYBEDİLDİ ve VAZGEÇİLDİ'yi ekler; REVİZYONDA ve
/// KAZANILDI kendi spec'leriyle gelir (enum'da yoklar: o hedeflere geçiş tanımsızdır, plan R4).
/// </summary>
public enum QuoteStatus
{
    Draft = 1,
    Sent = 2,
    Lost = 3,
    Abandoned = 4,
}

/// <summary>Durum kümeleri (spec 0007, Req 9, 10).</summary>
public static class QuoteStatuses
{
    /// <summary>
    /// Açık teklifler: GÖNDERİLDİ (+ REVİZYONDA, revizyon spec'iyle). Özet kartlar, yaş ve "Açık"
    /// süzgeci bu kümeyi kullanır.
    /// </summary>
    public static readonly QuoteStatus[] Open = [QuoteStatus.Sent];

    /// <summary>Son durumlar: buradan geçiş yoktur (BR-1).</summary>
    public static readonly QuoteStatus[] Closed = [QuoteStatus.Lost, QuoteStatus.Abandoned];

    public static bool IsOpen(QuoteStatus status) => Array.IndexOf(Open, status) >= 0;
}
