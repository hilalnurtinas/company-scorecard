using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Expenses;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.Domain.Users;

namespace CompanyScorecard.Domain.EventLog;

/// <summary>
/// Olay kaydı satırı (docs/domain.md, EventLog; spec 0007 Req 7). Salt eklemedir (değişmez 3): yalnız
/// fabrika metotlarıyla oluşur; değiştiren metot ve dışarıya açık setter yoktur. Kayıt anında koruyucu
/// ve veritabanı tetikleyicisi güncelleme/silmeyi ayrıca reddeder (plan R1). Ek bilgi yalnız kod ve
/// tarihtir: açıklama metinleri (kişisel bilgi olabilir) buraya girmez.
/// </summary>
public sealed class EventLogEntry : ITenantOwned
{
    /// <summary>Teklif olaylarının varlık türü.</summary>
    public const string QuoteEntityType = "quote";

    /// <summary>Gelir planı satırı olaylarının varlık türü (spec 0012).</summary>
    public const string RevenueLineEntityType = "revenue_line";

    /// <summary>Hedef olaylarının varlık türü (spec 0015).</summary>
    public const string TargetEntityType = "target";

    /// <summary>Gider olaylarının varlık türü (spec 0019).</summary>
    public const string ExpenseEntityType = "expense";

    /// <summary>Tekrarlı gider kuralı olaylarının varlık türü (spec 0019).</summary>
    public const string ExpenseRecurrenceEntityType = "expense_recurrence";

    /// <summary>Bir Excel aktarımı (spec 0021); varlık kimliği aktarımın kendi kimliğidir.</summary>
    public const string CustomerImportEntityType = "customer_import";

    /// <summary>Bir teklif aktarımı (spec 0022); varlık kimliği aktarımın kendi kimliğidir.</summary>
    public const string QuoteImportEntityType = "quote_import";

    /// <summary>Bir gider aktarımı (spec 0023); varlık kimliği aktarımın kendi kimliğidir.</summary>
    public const string ExpenseImportEntityType = "expense_import";

    /// <summary>Bir kullanıcı (spec 0024).</summary>
    public const string UserEntityType = "user";

    /// <summary>Bir kullanıcı daveti (spec 0024).</summary>
    public const string UserInvitationEntityType = "user_invitation";

    /// <summary>
    /// Bir müşteri teklif bağlantısı (spec 0029); ilgili kimlik teklif, sürüm <see cref="RevisionNo"/>. Ayrı varlık
    /// türü: teklif Geçmiş'i yalnız teklif olaylarını okur (plan 0029 R3).
    /// </summary>
    public const string QuoteShareLinkEntityType = "quote_share_link";

    /// <summary>
    /// Bir müşteri kararı (spec 0030); ilgili kimlik teklif, sürüm <see cref="RevisionNo"/>. Kullanıcısızdır
    /// (<see cref="UserId"/> yok): kararı oturumsuz müşteri verir.
    /// </summary>
    public const string CustomerDecisionEntityType = "customer_decision";

    /// <summary>
    /// Bir iş (spec 0031); ilgili kimlik işin teklifi. Teklif Geçmiş'i olayı ilgili kimlikten, satır Geçmiş'i
    /// satırın işinden okur (plan R6).
    /// </summary>
    public const string JobEntityType = "job";

    public const int EntityTypeMaxLength = 32;

    private EventLogEntry() { }

    public Guid Id { get; private init; }

    /// <summary>Ekleme sırası (veritabanı üretir); aynı andaki olayları sıralar.</summary>
    public long Sequence { get; private init; }

    public Guid OrganizationId { get; private init; }

    public string EntityType { get; private init; } = string.Empty;

    public Guid EntityId { get; private init; }

    public EventLogType Type { get; private init; }

    /// <summary>Eski durum; oluşturmada yok.</summary>
    public QuoteStatus? FromStatus { get; private init; }

    /// <summary>Yeni durum: teklif olaylarında her zaman dolu; satır olaylarında yok (spec 0012, plan R4).</summary>
    public QuoteStatus? ToStatus { get; private init; }

    /// <summary>
    /// Seçilen tarih: gönderim ya da kapanış tarihi; tahsilat olayında tahsilat tarihi; geri alma olayında
    /// geri alınan tahsilatın tarihi (spec 0013).
    /// </summary>
    public DateOnly? Date { get; private init; }

    /// <summary>Kayıp nedeni kodu (yalnız KAYBEDİLDİ).</summary>
    public LossReason? LossReason { get; private init; }

    /// <summary>Sürüm numarası: yalnız revizyon olaylarında (açılan ya da gönderilen sürüm).</summary>
    public int? RevisionNo { get; private init; }

    /// <summary>Açılan işin numarası: yalnız kazanma olayında (spec 0011 Req 12).</summary>
    public string? JobNumber { get; private init; }

    /// <summary>Dağıtım şablonu: yalnız kazanma olayında.</summary>
    public AllocationTemplate? AllocationTemplate { get; private init; }

    /// <summary>Taksit sayısı (tek seferlikte 1): yalnız kazanma olayında.</summary>
    public int? Installments { get; private init; }

    /// <summary>
    /// Tutar (spec 0012): tahsilat olayında tahsil edilen tutar; bölme olayında satırda kalan (tahsil
    /// edilen) kısım; geri alma olayında geri alınan tutar (spec 0013).
    /// </summary>
    public decimal? Amount { get; private init; }

    /// <summary>Eski değer (spec 0015 Req 10): hedef olayında eski hedef; hedef ilk kez konulduysa yok.</summary>
    public decimal? PreviousAmount { get; private init; }

    /// <summary>Hedefin kapsamı (spec 0015 Req 10): ay ya da elle çeyrek; yalnız hedef olayında.</summary>
    public TargetScope? TargetScope { get; private init; }

    /// <summary>Kalan tutar (spec 0012): kısmi tahsilatta yeni BEKLİYOR satıra geçen tutar.</summary>
    public decimal? RemainingAmount { get; private init; }

    /// <summary>Satırın dönemi (spec 0012): tahsilat ve bölme olaylarında.</summary>
    public Period? Period { get; private init; }

    /// <summary>
    /// Geçmiş ay düzeltmesi (BR-12; spec 0012 Req 12): tahsilat tarihi bu aydan önceki bir ayda. Yalnız
    /// tahsilat ve geri alma olayında (spec 0013 Req 7: geri almada da tahsilat tarihinin ayı).
    /// </summary>
    public bool? PastMonthCorrection { get; private init; }

    /// <summary>
    /// İlgili varlık (spec 0012): bölme olayında bölünmeden doğan yeni satır; geri alma olayında geri alma
    /// kaydı (gerekçe ve not orada; spec 0013 Req 7).
    /// </summary>
    public Guid? RelatedEntityId { get; private init; }

    /// <summary>Eski tarih (spec 0019 Req 10): yalnız gider değişikliği olayında.</summary>
    public DateOnly? PreviousDate { get; private init; }

    /// <summary>Gider kategorisi (spec 0019 Req 10): gider ve tekrar kuralı olaylarında (değişiklikte yeni).</summary>
    public Guid? CategoryId { get; private init; }

    /// <summary>Aktarılan kayıt sayısı (spec 0021 Req 10): yalnız aktarım olayında.</summary>
    public int? ItemCount { get; private init; }

    /// <summary>Rol değişikliğinde eski rol; davette davet edilen rol (spec 0024).</summary>
    public UserRole? FromRole { get; private init; }

    /// <summary>Rol değişikliğinde yeni rol (spec 0024).</summary>
    public UserRole? ToRole { get; private init; }

    /// <summary>İş geçişinde eski durum (spec 0031): her zaman AKTİF.</summary>
    public JobStatus? FromJobStatus { get; private init; }

    /// <summary>İş geçişinde yeni durum (spec 0031): TAMAMLANDI ya da İPTAL.</summary>
    public JobStatus? ToJobStatus { get; private init; }

    /// <summary>Son ay (spec 0034 Req 7): yalnız sonlandırma olayında.</summary>
    public Period? EndPeriod { get; private init; }

    /// <summary>İşlemi yapan kullanıcı; yalnız müşteri kararı olayında yok (spec 0030, plan R3).</summary>
    public Guid? UserId { get; private init; }

    /// <summary>İşlem zamanı: sunucu saati (enjekte edilen <see cref="TimeProvider"/>).</summary>
    public DateTimeOffset OccurredAt { get; private init; }

    /// <summary>Teklif oluşturuldu: yeni durum TASLAK.</summary>
    public static EventLogEntry QuoteCreated(Quote quote, Guid userId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(quote);
        return New(quote, EventLogType.Created, null, null, null, null, userId, now);
    }

    /// <summary>
    /// Teklif geçişi uygulandıktan sonra: tür ve yeni durum teklifin şimdiki durumundan, tarih gönderim ya
    /// da kapanış tarihinden, kayıp nedeni tekliften. Açıklama alınmaz. GÖNDERİLDİ → REVİZYONDA "revizyon
    /// açıldı" (yeni taslak sürümün numarası, tarih yok); REVİZYONDA → GÖNDERİLDİ "revizyon gönderildi"
    /// (gönderilen sürümün numarası ve gönderim tarihi) olur (spec 0008 Req 10).
    /// </summary>
    public static EventLogEntry QuoteTransitioned(
        Quote quote,
        QuoteStatus fromStatus,
        Guid userId,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(quote);
        if (!QuoteTransition.IsAllowed(fromStatus, quote.Status))
        {
            throw new InvalidOperationException("Olay, tanımlı bir geçişe karşılık gelmiyor.");
        }

        var (type, date, revisionNo) = (fromStatus, quote.Status) switch
        {
            (QuoteStatus.Sent, QuoteStatus.Revised) => (
                EventLogType.RevisionOpened,
                (DateOnly?)null,
                (int?)quote.DraftRevision!.RevisionNo
            ),
            (QuoteStatus.Revised, QuoteStatus.Sent) => (
                EventLogType.RevisionSent,
                quote.LastSentDate,
                quote.CurrentRevisionNo
            ),
            (_, QuoteStatus.Sent) => (EventLogType.Sent, quote.SentDate, null),
            (_, QuoteStatus.Lost) => (EventLogType.Lost, quote.ClosedDate, null),
            (_, QuoteStatus.Abandoned) => (EventLogType.Abandoned, quote.ClosedDate, null),
            _ => throw new InvalidOperationException("Geçiş olayı türü bilinmiyor."),
        };
        return New(quote, type, fromStatus, date, quote.LossReason, revisionNo, userId, now);
    }

    /// <summary>
    /// Teklif kazanıldıktan sonra (spec 0011 Req 12): GÖNDERİLDİ ya da REVİZYONDA → KAZANILDI; tarih kazanma
    /// tarihi, ek bilgi açılan işin numarası, şablon ve taksit sayısı (tek seferlikte 1).
    /// </summary>
    public static EventLogEntry QuoteWon(
        Quote quote,
        QuoteStatus fromStatus,
        string jobNumber,
        AllocationTemplate template,
        int installments,
        Guid userId,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(quote);
        if (quote.Status != QuoteStatus.Won || !QuoteTransition.IsAllowed(fromStatus, quote.Status))
        {
            throw new InvalidOperationException(
                "Olay, tanımlı bir kazanma geçişine karşılık gelmiyor."
            );
        }

        if (string.IsNullOrWhiteSpace(jobNumber) || jobNumber.Length > Jobs.JobNumber.MaxLength)
        {
            throw new ArgumentException("İş numarası geçersiz.", nameof(jobNumber));
        }

        if (!Enum.IsDefined(template))
        {
            throw new ArgumentOutOfRangeException(nameof(template), "Dağıtım şablonu geçersiz.");
        }

        if (installments < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(installments), "Taksit sayısı en az 1.");
        }

        return New(
            quote,
            EventLogType.Won,
            fromStatus,
            quote.ClosedDate,
            null,
            null,
            userId,
            now,
            new WonDetails(jobNumber, template, installments)
        );
    }

    /// <summary>
    /// Satır tahsil edildikten sonra (spec 0012 Req 12): ek bilgi iş numarası, dönem, tahsil edilen tutar
    /// (satırın şimdiki tutarı), tahsilat tarihi ve kısmi tahsilatta kalan tutar (tam tahsilatta yok).
    /// Tahsilat tarihinin ayı <paramref name="today"/>'in ayından önceyse geçmiş ay düzeltmesidir (BR-12).
    /// </summary>
    public static EventLogEntry LineCollected(
        RevenueLine line,
        string jobNumber,
        RevenueLine? remainder,
        DateOnly today,
        Guid userId,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(line);
        if (line.Status != RevenueLineStatus.Collected || line.CollectedDate is not { } date)
        {
            throw new InvalidOperationException(
                "Olay, tahsil edilmiş bir satıra karşılık gelmiyor."
            );
        }

        if (remainder is not null && !IsRemainderOf(line, remainder))
        {
            throw new ArgumentException("Kalan satır bu satırdan doğmamış.", nameof(remainder));
        }

        return NewLineEvent(
            line,
            EventLogType.Collected,
            jobNumber,
            userId,
            now,
            new LineDetails(
                line.Amount,
                remainder?.Amount,
                date,
                Common.Period.FromDate(date) < Common.Period.FromDate(today),
                null
            )
        );
    }

    /// <summary>
    /// Kısmi tahsilatta satır bölündükten sonra (spec 0012 Req 12, BR-8): tek olay — varlık eski (tahsil
    /// edilen) satır, ilgili varlık yeni BEKLİYOR satır; ek bilgi iş numarası, dönem, satırda kalan tutar ve
    /// yeni satıra geçen kalan tutar. Yeni satırın geçmişi aynı olayı "bölünerek oluştu" olarak okur.
    /// </summary>
    public static EventLogEntry LineSplit(
        RevenueLine original,
        RevenueLine remainder,
        string jobNumber,
        Guid userId,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(remainder);
        if (original.Status != RevenueLineStatus.Collected || !IsRemainderOf(original, remainder))
        {
            throw new InvalidOperationException("Olay, tanımlı bir bölmeye karşılık gelmiyor.");
        }

        return NewLineEvent(
            original,
            EventLogType.LineSplit,
            jobNumber,
            userId,
            now,
            new LineDetails(original.Amount, remainder.Amount, null, null, remainder.Id)
        );
    }

    /// <summary>
    /// Satırın tahsilatı geri alındıktan sonra (spec 0013 Req 7): ek bilgi iş numarası, dönem, geri alınan
    /// tutar ve geri alınan tahsilatın tarihi; ilgili varlık geri alma kaydıdır. Gerekçe ve not olaya girmez
    /// (spec 0007 Req 7, KVKK) — geri alma kaydındadır. Tahsilat tarihinin ayı <paramref name="today"/>'in
    /// ayından önceyse geçmiş ay düzeltmesidir; satırın dönemine bakılmaz (BR-12).
    /// </summary>
    public static EventLogEntry LineCollectionReversed(
        RevenueLine line,
        CollectionReversal reversal,
        string jobNumber,
        DateOnly today,
        Guid userId,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(reversal);
        if (
            line.Status != RevenueLineStatus.Pending
            || reversal.RevenueLineId != line.Id
            || reversal.OrganizationId != line.OrganizationId
        )
        {
            throw new InvalidOperationException(
                "Olay, bu satırın tahsilatının geri alınmasına karşılık gelmiyor."
            );
        }

        return NewLineEvent(
            line,
            EventLogType.CollectionReversed,
            jobNumber,
            userId,
            now,
            new LineDetails(
                reversal.Amount,
                null,
                reversal.CollectedDate,
                Common.Period.FromDate(reversal.CollectedDate) < Common.Period.FromDate(today),
                reversal.Id
            )
        );
    }

    /// <summary>
    /// Hedef değiştikten sonra (spec 0015 Req 10): varlık hedef, ilgili varlık tarihçe satırı; ek bilgi dönem
    /// (çeyrekte son ayın dönemi), yeni değer (kaldırmada yok), eski değer (ilk koymada yok), kapsam ve geçmiş
    /// ay işareti — tarihçe satırıyla aynı. Kullanıcı ve zaman tarihçe satırındandır. Metin yoktur.
    /// </summary>
    public static EventLogEntry TargetChanged(Target target, TargetChange change)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(change);
        if (
            change.TargetId != target.Id
            || change.OrganizationId != target.OrganizationId
            || change.Amount != target.Amount
        )
        {
            throw new InvalidOperationException(
                "Olay, bu hedefin son değişikliğine karşılık gelmiyor."
            );
        }

        return new EventLogEntry
        {
            Id = Guid.CreateVersion7(change.ChangedAt),
            OrganizationId = target.OrganizationId,
            EntityType = TargetEntityType,
            EntityId = target.Id,
            Type = EventLogType.TargetChanged,
            Amount = change.Amount,
            PreviousAmount = change.PreviousAmount,
            Period = target.LastPeriod,
            TargetScope = target.Scope,
            PastMonthCorrection = change.PastMonthCorrection,
            RelatedEntityId = change.Id,
            UserId = change.ChangedBy,
            OccurredAt = change.ChangedAt,
        };
    }

    /// <summary>
    /// Gider eklendi (spec 0019 Req 10): tarih, ay, tutar, kategori, kural (varsa) ve geçmiş ay işareti (giderin
    /// ayı bu aydan önce; BR-12). Açıklama yazılmaz (KVKK).
    /// </summary>
    public static EventLogEntry ExpenseAdded(
        Expense expense,
        Guid userId,
        DateOnly today,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(expense);
        return NewExpenseEvent(
            expense,
            EventLogType.ExpenseAdded,
            null,
            null,
            expense.IsPastPeriod(today),
            userId,
            now
        );
    }

    /// <summary>
    /// Gider değişti (spec 0019 Req 10): yeni ve eski tarih, yeni ve eski tutar, yeni kategori; geçmiş ay işareti
    /// eski ya da yeni tarihin ayı bu aydan önceyse (BR-12).
    /// </summary>
    public static EventLogEntry ExpenseChanged(
        Expense expense,
        ExpenseChange change,
        Guid userId,
        DateOnly today,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(expense);
        ArgumentNullException.ThrowIfNull(change);
        return NewExpenseEvent(
            expense,
            EventLogType.ExpenseChanged,
            change.PreviousDate,
            change.PreviousAmount,
            expense.IsPastPeriod(today)
                || ExpensePeriods.IsPast(Common.Period.FromDate(change.PreviousDate), today),
            userId,
            now
        );
    }

    /// <summary>Gider silindi (spec 0019 Req 10): silinen giderin tarihi, tutarı, kategorisi.</summary>
    public static EventLogEntry ExpenseDeleted(
        Expense expense,
        Guid userId,
        DateOnly today,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(expense);
        return NewExpenseEvent(
            expense,
            EventLogType.ExpenseDeleted,
            null,
            null,
            expense.IsPastPeriod(today),
            userId,
            now
        );
    }

    /// <summary>
    /// Tekrar kuralı eklendi, değişti ya da bitirildi (spec 0019 Req 10): ay = başlangıç ayı (bitirmede son ay),
    /// tutar ve kategori kuralın güncel değerleri; önceki tutar yalnız değişiklikte. Geçmiş ay işareti yok:
    /// kural onaylanmış gideri değiştirmez (Req 8).
    /// </summary>
    public static EventLogEntry ExpenseRecurrenceChanged(
        ExpenseRecurrence recurrence,
        EventLogType type,
        decimal? previousAmount,
        Guid userId,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(recurrence);
        if (
            type
            is not (
                EventLogType.ExpenseRecurrenceAdded
                or EventLogType.ExpenseRecurrenceChanged
                or EventLogType.ExpenseRecurrenceEnded
            )
        )
        {
            throw new ArgumentOutOfRangeException(nameof(type), "Kural olayı değil.");
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        return new EventLogEntry
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = recurrence.OrganizationId,
            EntityType = ExpenseRecurrenceEntityType,
            EntityId = recurrence.Id,
            Type = type,
            Amount = recurrence.Amount,
            PreviousAmount = type == EventLogType.ExpenseRecurrenceChanged ? previousAmount : null,
            Period =
                type == EventLogType.ExpenseRecurrenceEnded
                    ? recurrence.EndPeriod
                    : recurrence.StartPeriod,
            CategoryId = recurrence.CategoryId,
            UserId = userId,
            OccurredAt = now,
        };
    }

    /// <summary>
    /// Müşteriler Excel'den aktarıldı (spec 0021 Req 10): aktarılan müşteri sayısı, kullanıcı, zaman. Dosya adı,
    /// hücre içeriği ve kişisel veri yazılmaz (KVKK).
    /// </summary>
    public static EventLogEntry CustomersImported(
        Guid organizationId,
        Guid importId,
        int count,
        Guid userId,
        DateTimeOffset now
    ) =>
        Imported(
            CustomerImportEntityType,
            EventLogType.CustomersImported,
            organizationId,
            importId,
            count,
            userId,
            now
        );

    /// <summary>
    /// Açık teklifler Excel'den aktarıldı (spec 0022 Req 6): aktarılan teklif sayısı, kullanıcı, zaman. Her teklifin
    /// kendi oluşturma ve gönderim olayları ayrıca yazılır; konu, not ve dosya adı yazılmaz (KVKK).
    /// </summary>
    public static EventLogEntry QuotesImported(
        Guid organizationId,
        Guid importId,
        int count,
        Guid userId,
        DateTimeOffset now
    ) =>
        Imported(
            QuoteImportEntityType,
            EventLogType.QuotesImported,
            organizationId,
            importId,
            count,
            userId,
            now
        );

    /// <summary>Kullanıcı davet edildi (spec 0024 Req 10): davet kimliği ve rol (<see cref="ToRole"/>).</summary>
    public static EventLogEntry UserInvited(
        UserInvitation invitation,
        Guid userId,
        DateTimeOffset now
    ) =>
        UserEvent(
            EventLogType.UserInvited,
            UserInvitationEntityType,
            invitation.OrganizationId,
            invitation.Id,
            userId,
            now,
            toRole: invitation.Role
        );

    public static EventLogEntry UserInvitationRenewed(
        UserInvitation invitation,
        Guid userId,
        DateTimeOffset now
    ) =>
        UserEvent(
            EventLogType.UserInvitationRenewed,
            UserInvitationEntityType,
            invitation.OrganizationId,
            invitation.Id,
            userId,
            now
        );

    public static EventLogEntry UserInvitationRevoked(
        UserInvitation invitation,
        Guid userId,
        DateTimeOffset now
    ) =>
        UserEvent(
            EventLogType.UserInvitationRevoked,
            UserInvitationEntityType,
            invitation.OrganizationId,
            invitation.Id,
            userId,
            now
        );

    /// <summary>Davet kabul edildi: olayın kullanıcısı yeni kullanıcı, ilgili kimlik davet.</summary>
    public static EventLogEntry UserInvitationAccepted(
        UserInvitation invitation,
        User user,
        DateTimeOffset now
    ) =>
        UserEvent(
            EventLogType.UserInvitationAccepted,
            UserEntityType,
            invitation.OrganizationId,
            user.Id,
            user.Id,
            now,
            toRole: user.Role,
            relatedEntityId: invitation.Id
        );

    public static EventLogEntry UserRoleChanged(
        User user,
        UserRole from,
        Guid userId,
        DateTimeOffset now
    ) =>
        UserEvent(
            EventLogType.UserRoleChanged,
            UserEntityType,
            user.OrganizationId,
            user.Id,
            userId,
            now,
            from,
            user.Role
        );

    public static EventLogEntry UserDeactivated(User user, Guid userId, DateTimeOffset now) =>
        UserEvent(
            EventLogType.UserDeactivated,
            UserEntityType,
            user.OrganizationId,
            user.Id,
            userId,
            now
        );

    public static EventLogEntry UserReactivated(User user, Guid userId, DateTimeOffset now) =>
        UserEvent(
            EventLogType.UserReactivated,
            UserEntityType,
            user.OrganizationId,
            user.Id,
            userId,
            now
        );

    /// <summary>
    /// Müşteri bağlantısı olayı (spec 0029 Req 8): bağlantı kimliği, teklif (ilgili kimlik) ve bağlı sürüm. Bağlantı ve
    /// özeti yazılmaz.
    /// </summary>
    public static EventLogEntry QuoteShareLinkEvent(
        EventLogType type,
        QuoteShareLink link,
        Guid userId,
        DateTimeOffset now
    )
    {
        if (
            type
            is not (
                EventLogType.QuoteShareLinkCreated
                or EventLogType.QuoteShareLinkRenewed
                or EventLogType.QuoteShareLinkRevoked
            )
        )
        {
            throw new ArgumentOutOfRangeException(nameof(type), "Bağlantı olayı değil.");
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        return new EventLogEntry
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = link.OrganizationId,
            EntityType = QuoteShareLinkEntityType,
            EntityId = link.Id,
            Type = type,
            RelatedEntityId = link.QuoteId,
            RevisionNo = link.RevisionNo,
            UserId = userId,
            OccurredAt = now,
        };
    }

    /// <summary>
    /// Müşteri kararı olayı (spec 0030 Req 10): karar kimliği, teklif (ilgili kimlik), sürüm ve tür. Ad soyad, gerekçe
    /// ve bağlantı yazılmaz; kullanıcı yoktur.
    /// </summary>
    public static EventLogEntry CustomerDecided(CustomerDecision decision)
    {
        ArgumentNullException.ThrowIfNull(decision);
        return new EventLogEntry
        {
            Id = Guid.CreateVersion7(decision.DecidedAt),
            OrganizationId = decision.OrganizationId,
            EntityType = CustomerDecisionEntityType,
            EntityId = decision.Id,
            Type = decision.Kind switch
            {
                CustomerDecisionKind.Approved => EventLogType.CustomerApproved,
                CustomerDecisionKind.Rejected => EventLogType.CustomerRejected,
                _ => throw new ArgumentOutOfRangeException(
                    nameof(decision),
                    "Karar türü bilinmiyor."
                ),
            },
            RelatedEntityId = decision.QuoteId,
            RevisionNo = decision.RevisionNo,
            UserId = null,
            OccurredAt = decision.DecidedAt,
        };
    }

    /// <summary>
    /// İş kapandıktan sonra (spec 0031 Req 11): varlık iş, ilgili varlık işin teklifi; ek bilgi iş no, eski → yeni
    /// durum; iptalde tahsil edilmemiş (düşen) satır sayısı ve tutarı. Kullanıcı ve zaman işin kapanış
    /// bilgisindendir. Gerekçe yazılmaz (spec 0007 Req 7, KVKK) — işin kaydındadır. <paramref name="lines"/> işin
    /// tüm satırlarıdır.
    /// </summary>
    public static EventLogEntry JobTransitioned(Job job, IReadOnlyCollection<RevenueLine> lines)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(lines);
        if (
            job.Status is not (JobStatus.Completed or JobStatus.Cancelled)
            || job.ClosedBy is not { } userId
            || job.ClosedAt is not { } closedAt
        )
        {
            throw new InvalidOperationException("Olay, kapanmış bir işe karşılık gelmiyor.");
        }

        if (lines.Any(l => l.JobId != job.Id))
        {
            throw new ArgumentException("Satırlar bu işin satırları değil.", nameof(lines));
        }

        var open = lines.Where(l => l.Status != RevenueLineStatus.Collected).ToList();
        var cancelled = job.Status == JobStatus.Cancelled;
        return new EventLogEntry
        {
            Id = Guid.CreateVersion7(closedAt),
            OrganizationId = job.OrganizationId,
            EntityType = JobEntityType,
            EntityId = job.Id,
            Type = cancelled ? EventLogType.JobCancelled : EventLogType.JobCompleted,
            RelatedEntityId = job.QuoteId,
            JobNumber = job.Number,
            FromJobStatus = JobStatus.Active,
            ToJobStatus = job.Status,
            ItemCount = cancelled ? open.Count : null,
            Amount = cancelled ? open.Sum(l => l.Amount) : null,
            UserId = userId,
            OccurredAt = closedAt,
        };
    }

    /// <summary>
    /// Süresiz iş sonlandırıldıktan sonra (spec 0034 Req 7; plan R5): varlık iş, ilgili varlık işin teklifi; ek bilgi iş
    /// no, son ay, silinen satır sayısı ve tutarı (iptal olayının sayı/tutar alanlarında). Kullanıcı işin sonlandırma
    /// bilgisindendir; iş AKTİF kalır (durum alanları yok). <paramref name="removed"/> sonlandırmada silinen satırlardır
    /// (boş olabilir: son ay son satırın dönemi).
    /// </summary>
    public static EventLogEntry JobEnded(
        Job job,
        IReadOnlyCollection<RevenueLine> removed,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(removed);
        if (
            job.Status != JobStatus.Active
            || job.EndedPeriod is not { } endPeriod
            || job.EndedBy is not { } userId
        )
        {
            throw new InvalidOperationException("Olay, sonlandırılmış bir işe karşılık gelmiyor.");
        }

        if (removed.Any(l => l.JobId != job.Id || l.Period <= endPeriod))
        {
            throw new ArgumentException(
                "Satırlar bu işin son aydan sonraki satırları değil.",
                nameof(removed)
            );
        }

        return new EventLogEntry
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = job.OrganizationId,
            EntityType = JobEntityType,
            EntityId = job.Id,
            Type = EventLogType.JobEnded,
            RelatedEntityId = job.QuoteId,
            JobNumber = job.Number,
            EndPeriod = endPeriod,
            ItemCount = removed.Count,
            Amount = removed.Sum(l => l.Amount),
            UserId = userId,
            OccurredAt = now,
        };
    }

    /// <summary>
    /// Teklifsiz iş açıldıktan sonra (spec 0036 Req 9): varlık iş, ilgili varlık yok; ek bilgi iş no, şablon ve satır
    /// sayısı (<see cref="Job.Installments"/>: aylık tekrarlıda ay sayısı, süresizde ilk plandaki satır sayısı — kazanma
    /// olayının alanlarında). Konu, tutar ve müşteri yazılmaz; geçmiş ay işareti yoktur. Yalnız AKTİF, teklifsiz iş.
    /// </summary>
    public static EventLogEntry JobOpenedDirect(Job job, Guid userId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (!job.IsDirect || job.Status != JobStatus.Active)
        {
            throw new InvalidOperationException(
                "Olay, yeni açılmış teklifsiz bir işe karşılık gelmiyor."
            );
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        return new EventLogEntry
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = job.OrganizationId,
            EntityType = JobEntityType,
            EntityId = job.Id,
            Type = EventLogType.JobOpened,
            JobNumber = job.Number,
            AllocationTemplate = job.Template,
            Installments = job.Installments,
            UserId = userId,
            OccurredAt = now,
        };
    }

    private static EventLogEntry UserEvent(
        EventLogType type,
        string entityType,
        Guid organizationId,
        Guid entityId,
        Guid userId,
        DateTimeOffset now,
        UserRole? fromRole = null,
        UserRole? toRole = null,
        Guid? relatedEntityId = null
    )
    {
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("Kurum kimliği boş olamaz.", nameof(organizationId));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        return new EventLogEntry
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = organizationId,
            EntityType = entityType,
            EntityId = entityId,
            Type = type,
            FromRole = fromRole,
            ToRole = toRole,
            RelatedEntityId = relatedEntityId,
            UserId = userId,
            OccurredAt = now,
        };
    }

    /// <summary>
    /// Giderler Excel'den aktarıldı (spec 0023 Req 6): sayı, kullanıcı, zaman. Her giderin kendi "gider eklendi" olayı
    /// ayrıca yazılır; açıklama ve dosya adı yazılmaz (KVKK).
    /// </summary>
    public static EventLogEntry ExpensesImported(
        Guid organizationId,
        Guid importId,
        int count,
        Guid userId,
        DateTimeOffset now
    ) =>
        Imported(
            ExpenseImportEntityType,
            EventLogType.ExpensesImported,
            organizationId,
            importId,
            count,
            userId,
            now
        );

    private static EventLogEntry Imported(
        string entityType,
        EventLogType type,
        Guid organizationId,
        Guid importId,
        int count,
        Guid userId,
        DateTimeOffset now
    )
    {
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("Kurum kimliği boş olamaz.", nameof(organizationId));
        }

        if (importId == Guid.Empty)
        {
            throw new ArgumentException("Aktarım kimliği boş olamaz.", nameof(importId));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        return new EventLogEntry
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = organizationId,
            EntityType = entityType,
            EntityId = importId,
            Type = type,
            ItemCount = count,
            UserId = userId,
            OccurredAt = now,
        };
    }

    private static EventLogEntry NewExpenseEvent(
        Expense expense,
        EventLogType type,
        DateOnly? previousDate,
        decimal? previousAmount,
        bool pastMonthCorrection,
        Guid userId,
        DateTimeOffset now
    )
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        return new EventLogEntry
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = expense.OrganizationId,
            EntityType = ExpenseEntityType,
            EntityId = expense.Id,
            Type = type,
            Date = expense.Date,
            PreviousDate = previousDate,
            Amount = expense.Amount,
            PreviousAmount = previousAmount,
            Period = expense.Period,
            CategoryId = expense.CategoryId,
            PastMonthCorrection = pastMonthCorrection,
            RelatedEntityId = expense.RecurrenceId,
            UserId = userId,
            OccurredAt = now,
        };
    }

    private static bool IsRemainderOf(RevenueLine line, RevenueLine remainder) =>
        remainder.Id != line.Id
        && remainder.OrganizationId == line.OrganizationId
        && remainder.JobId == line.JobId
        && remainder.Period == line.Period
        && remainder.Status == RevenueLineStatus.Pending
        && remainder.Amount > 0;

    private static EventLogEntry NewLineEvent(
        RevenueLine line,
        EventLogType type,
        string jobNumber,
        Guid userId,
        DateTimeOffset now,
        LineDetails details
    )
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        if (string.IsNullOrWhiteSpace(jobNumber) || jobNumber.Length > Jobs.JobNumber.MaxLength)
        {
            throw new ArgumentException("İş numarası geçersiz.", nameof(jobNumber));
        }

        return new EventLogEntry
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = line.OrganizationId,
            EntityType = RevenueLineEntityType,
            EntityId = line.Id,
            Type = type,
            Date = details.Date,
            JobNumber = jobNumber,
            Amount = details.Amount,
            RemainingAmount = details.RemainingAmount,
            Period = line.Period,
            PastMonthCorrection = details.PastMonthCorrection,
            RelatedEntityId = details.RelatedEntityId,
            UserId = userId,
            OccurredAt = now,
        };
    }

    private static EventLogEntry New(
        Quote quote,
        EventLogType type,
        QuoteStatus? fromStatus,
        DateOnly? date,
        LossReason? lossReason,
        int? revisionNo,
        Guid userId,
        DateTimeOffset now,
        WonDetails? won = null
    )
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        return new EventLogEntry
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = quote.OrganizationId,
            EntityType = QuoteEntityType,
            EntityId = quote.Id,
            Type = type,
            FromStatus = fromStatus,
            ToStatus = quote.Status,
            Date = date,
            LossReason = lossReason,
            RevisionNo = revisionNo,
            JobNumber = won?.JobNumber,
            AllocationTemplate = won?.Template,
            Installments = won?.Installments,
            UserId = userId,
            OccurredAt = now,
        };
    }

    /// <summary>Satır olayının ek bilgisi.</summary>
    private sealed record LineDetails(
        decimal Amount,
        decimal? RemainingAmount,
        DateOnly? Date,
        bool? PastMonthCorrection,
        Guid? RelatedEntityId
    );

    /// <summary>Kazanma olayının ek bilgisi.</summary>
    private sealed record WonDetails(
        string JobNumber,
        AllocationTemplate Template,
        int Installments
    );
}
