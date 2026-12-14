namespace CompanyScorecard.Domain.Quotes;

/// <summary>Müşterinin bir teklif sürümüne verdiği karar (spec 0030): onay ya da red. Teklif durumu değildir.</summary>
public enum CustomerDecisionKind
{
    Approved = 1,
    Rejected = 2,
}
