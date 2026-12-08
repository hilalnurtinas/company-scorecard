namespace CompanyScorecard.Domain.Quotes;

/// <summary>Kayıp nedeni (BR-2): fiyat · rakip · zamanlama · diğer. "Diğer" açıklama ister.</summary>
public enum LossReason
{
    Price = 1,
    Competitor = 2,
    Timing = 3,
    Other = 4,
}
