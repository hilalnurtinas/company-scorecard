namespace CompanyScorecard.Domain.Quotes;

/// <summary>
/// Teklif durumu (BR-1). Spec 0006 yalnız TASLAK'ı üretir; geçişler (GÖNDERİLDİ, REVİZYONDA,
/// KAZANILDI, KAYBEDİLDİ, VAZGEÇİLDİ) sonraki spec'lerle eklenir.
/// </summary>
public enum QuoteStatus
{
    Draft = 1,
}
