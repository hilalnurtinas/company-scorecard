namespace CompanyScorecard.Domain.EventLog;

/// <summary>
/// Olay türü (spec 0007, Req 7): teklif oluşturma ve geçişleri; spec 0008 Req 10: revizyonun açılması
/// (GÖNDERİLDİ → REVİZYONDA) ve gönderilmesi (REVİZYONDA → GÖNDERİLDİ); spec 0011 Req 12: kazanma;
/// spec 0012 Req 12: gelir planı satırının tahsili ve kısmi tahsilatta bölünmesi; spec 0013 Req 7:
/// tahsilatın geri alınması; spec 0015 Req 10: hedef değişikliği (ay ya da elle çeyrek).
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
    TargetChanged = 11,

    /// <summary>Gider eklendi (spec 0019; öneri onayı dahil).</summary>
    ExpenseAdded = 12,

    /// <summary>Gider değişti (spec 0019).</summary>
    ExpenseChanged = 13,

    /// <summary>Gider silindi (spec 0019).</summary>
    ExpenseDeleted = 14,

    /// <summary>Tekrarlı gider kuralı eklendi (spec 0019).</summary>
    ExpenseRecurrenceAdded = 15,

    /// <summary>Tekrarlı gider kuralı değişti (spec 0019).</summary>
    ExpenseRecurrenceChanged = 16,

    /// <summary>Tekrarlı gider kuralı bitirildi (spec 0019).</summary>
    ExpenseRecurrenceEnded = 17,

    /// <summary>Müşteriler Excel'den aktarıldı (spec 0021): yalnız sayı, kişisel veri yok.</summary>
    CustomersImported = 18,

    /// <summary>Açık teklifler Excel'den aktarıldı (spec 0022): yalnız sayı, kişisel veri yok.</summary>
    QuotesImported = 19,

    /// <summary>Giderler Excel'den aktarıldı (spec 0023): yalnız sayı, açıklama yok.</summary>
    ExpensesImported = 20,

    /// <summary>Kullanıcı davet edildi (spec 0024): davet kimliği ve rol; e-posta, ad ve bağlantı yok.</summary>
    UserInvited = 21,

    /// <summary>Davet bağlantısı yenilendi (spec 0024).</summary>
    UserInvitationRenewed = 22,

    /// <summary>Davet geri alındı (spec 0024).</summary>
    UserInvitationRevoked = 23,

    /// <summary>Davet kabul edildi, kullanıcı oluştu (spec 0024): ilgili kimlik yeni kullanıcı.</summary>
    UserInvitationAccepted = 24,

    /// <summary>Kullanıcının rolü değişti (spec 0024): eski → yeni rol.</summary>
    UserRoleChanged = 25,

    /// <summary>Kullanıcının erişimi kapatıldı (spec 0024).</summary>
    UserDeactivated = 26,

    /// <summary>Kullanıcının erişimi açıldı (spec 0024).</summary>
    UserReactivated = 27,

    /// <summary>Müşteri teklif bağlantısı oluşturuldu (spec 0029): teklif ve sürüm; bağlantı yok.</summary>
    QuoteShareLinkCreated = 28,

    /// <summary>Müşteri teklif bağlantısı yenilendi (spec 0029): eskisi geri alındı, yenisi oluştu.</summary>
    QuoteShareLinkRenewed = 29,

    /// <summary>Müşteri teklif bağlantısı geri alındı (spec 0029).</summary>
    QuoteShareLinkRevoked = 30,

    /// <summary>Müşteri teklifi onayladı (spec 0030): teklif ve sürüm; ad ve gerekçe yok, kullanıcısız.</summary>
    CustomerApproved = 31,

    /// <summary>Müşteri teklifi reddetti (spec 0030): teklif ve sürüm; ad ve gerekçe yok, kullanıcısız.</summary>
    CustomerRejected = 32,

    /// <summary>İş tamamlandı (spec 0031): iş no, AKTİF → TAMAMLANDI; gerekçe yok.</summary>
    JobCompleted = 33,

    /// <summary>İş iptal edildi (spec 0031): iş no, AKTİF → İPTAL, düşen satır sayısı ve tutarı; gerekçe yok.</summary>
    JobCancelled = 34,

    /// <summary>
    /// Süresiz iş sonlandırıldı (spec 0034 Req 7): iş no, son ay, silinen satır sayısı ve tutarı; iş AKTİF kalır.
    /// </summary>
    JobEnded = 35,

    /// <summary>
    /// Teklifsiz iş açıldı (doğrudan sözleşme; spec 0036 Req 9): iş no, şablon, satır sayısı; konu, tutar ve müşteri yok.
    /// </summary>
    JobOpened = 36,
}
