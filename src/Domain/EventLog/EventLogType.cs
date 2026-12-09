namespace CompanyScorecard.Domain.EventLog;

/// <summary>Olay türü (spec 0007, Req 7): teklif oluşturma ve geçişleri.</summary>
public enum EventLogType
{
    Created = 1,
    Sent = 2,
    Lost = 3,
    Abandoned = 4,
}
