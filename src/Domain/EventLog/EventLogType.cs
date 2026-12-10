namespace CompanyScorecard.Domain.EventLog;

/// <summary>
/// Olay türü (spec 0007, Req 7): teklif oluşturma ve geçişleri; spec 0008 Req 10: revizyonun açılması
/// (GÖNDERİLDİ → REVİZYONDA) ve gönderilmesi (REVİZYONDA → GÖNDERİLDİ); spec 0011 Req 12: kazanma;
/// spec 0012 Req 12: gelir planı satırının tahsili ve kısmi tahsilatta bölünmesi; spec 0013 Req 7:
/// tahsilatın geri alınması.
/// </summary>
public enum EventLogType
{
    Created = 1,
    Sent = 2,
    Lost = 3,
    Abandoned = 4,
    RevisionOpened = 5,
    RevisionSent = 6,
    Won = 7,
    Collected = 8,
    LineSplit = 9,
    CollectionReversed = 10,
}
