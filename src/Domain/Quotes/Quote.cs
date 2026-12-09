using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Customers;

namespace CompanyScorecard.Domain.Quotes;

/// <summary>
/// Teklif (spec 0006). Oluşturulduğu anda TASLAK, R0 ve <c>TKF-YYYY-NNN</c> numarasını alır; numara ve
/// sürüm sonradan değişmez (Req 2). TASLAK'ta düzenleme R0'ın kendisini değiştirir (Req 4). Teklif
/// silinmez (Req 5). Müşteri ve sorumlunun kurumdan olduğu Application kurallarında denetlenir.
/// Durum geçişleri (spec 0007): <see cref="Send"/>, <see cref="Lose"/>, <see cref="Abandon"/>; spec 0011:
/// <see cref="Win"/>; izinli
/// çiftler <see cref="QuoteTransition"/>'da. Gönderilen teklif donar: hiçbir alanı düzenlenemez.
/// Revizyon (spec 0008): <see cref="OpenRevision"/> GÖNDERİLDİ teklifte son gönderilmiş sürümün kopyası
/// olarak yeni taslak sürüm açar; <see cref="UpdateRevision"/> yalnız taslağın sürüm alanlarını,
/// <see cref="SendRevision"/> taslağı dondurur ve geçerli sürüm yapar. Gönderilmiş sürüm değişmez.
/// </summary>
public sealed class Quote : ITenantOwned
{
    private readonly List<QuoteRevision> _revisions = [];

    private Quote() { }

    public Guid Id { get; private set; }

    public Guid OrganizationId { get; private set; }

    /// <summary>Numaranın yılı: oluşturma anının kurum takvimindeki yılı (teklif tarihinin değil).</summary>
    public int Year { get; private set; }

    public int Sequence { get; private set; }

    /// <summary>Görünen numara (<see cref="QuoteNumber"/>); saklanır, değişmez.</summary>
    public string Number { get; private set; } = string.Empty;

    public QuoteStatus Status { get; private set; }

    public Guid CustomerId { get; private set; }

    public Guid AssigneeUserId { get; private set; }

    /// <summary>Arama anahtarı: katlanmış numara + konu (<see cref="CustomerText.Fold"/>).</summary>
    public string SearchKey { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Son değişiklik anı; liste bu alana göre sıralanır (Req 7).</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>
    /// İlk gönderim tarihi (R0'ın, kurum takvimi); TASLAK'ta yok. Yaş buradan sayılır, revizyon onu
    /// değiştirmez (spec 0008 Req 8).
    /// </summary>
    public DateOnly? SentDate { get; private set; }

    /// <summary>
    /// Geçerli sürümün numarası: son gönderilmiş sürüm; TASLAK'ta R0 (spec 0008 Req 7, plan R2).
    /// Gönderimle aynı kayıtta ilerler.
    /// </summary>
    public int CurrentRevisionNo { get; private set; }

    /// <summary>Kapanış tarihi (KAYBEDİLDİ ya da VAZGEÇİLDİ); KAZANILDI'da kazanma tarihi (plan 0011 R3).</summary>
    public DateOnly? ClosedDate { get; private set; }

    /// <summary>Kayıp nedeni; yalnız KAYBEDİLDİ'de.</summary>
    public LossReason? LossReason { get; private set; }

    /// <summary>
    /// Kayıp/vazgeçme açıklaması (en çok 500). Kişisel bilgi içerebilir: olay kaydına girmez, hiçbir
    /// istisna mesajı içermez (KVKK, Req 7 ve 14).
    /// </summary>
    public string? ClosingNote { get; private set; }

    /// <summary>İyimser kilit sürümü (PostgreSQL <c>xmin</c>); veritabanı üretir.</summary>
    public uint Version { get; private set; }

    public IReadOnlyList<QuoteRevision> Revisions => _revisions;

    /// <summary>Geçerli sürüm: son gönderilmiş sürüm; TASLAK'ta R0 (spec 0008 Req 7).</summary>
    public QuoteRevision CurrentRevision =>
        _revisions.Single(r => r.RevisionNo == CurrentRevisionNo);

    /// <summary>En yüksek numaralı sürüm (REVİZYONDA'da taslak, aksi halde çoğunlukla geçerli sürüm).</summary>
    public QuoteRevision LatestRevision => _revisions.MaxBy(r => r.RevisionNo)!;

    /// <summary>REVİZYONDA'daki taslak sürüm; başka durumda yok.</summary>
    public QuoteRevision? DraftRevision => Status == QuoteStatus.Revised ? LatestRevision : null;

    /// <summary>Son gönderim tarihi: geçerli sürümün gönderim tarihi; TASLAK'ta yok.</summary>
    public DateOnly? LastSentDate => CurrentRevision.SentDate;

    public static Quote Create(
        Guid organizationId,
        QuoteNumber number,
        Guid customerId,
        Guid assigneeUserId,
        QuoteContent content,
        DateTimeOffset now
    )
    {
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("Kurum kimliği boş olamaz.", nameof(organizationId));
        }

        if (number.Year != OrganizationClock.Year(now))
        {
            throw new ArgumentException(
                "Numaranın yılı oluşturma anının yılı olmalı.",
                nameof(number)
            );
        }

        var quote = new Quote
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = organizationId,
            Year = number.Year,
            Sequence = number.Sequence,
            Number = number.ToString(),
            Status = QuoteStatus.Draft,
            CurrentRevisionNo = QuoteRevision.InitialRevisionNo,
            CreatedAt = now,
        };
        quote._revisions.Add(
            QuoteRevision.CreateInitial(
                organizationId,
                quote.Id,
                content,
                OrganizationClock.Today(now),
                now
            )
        );
        quote.Apply(customerId, assigneeUserId, now);
        return quote;
    }

    /// <summary>
    /// TASLAK teklifin numara ve sürüm dışındaki tüm alanlarını değiştirir (Req 4): R0 yerinde
    /// düzenlenir. TASLAK dışı teklif bu yolla değişmez.
    /// </summary>
    public void UpdateDraft(
        Guid customerId,
        Guid assigneeUserId,
        QuoteContent content,
        DateTimeOffset now
    )
    {
        if (Status != QuoteStatus.Draft)
        {
            throw new InvalidOperationException("Yalnız TASLAK teklif düzenlenebilir.");
        }

        CurrentRevision.Apply(content, OrganizationClock.Today(now));
        Apply(customerId, assigneeUserId, now);
    }

    /// <summary>
    /// Geçiş tarihinin kuralı (Req 1–3): kurumun bugününden ileri olamaz; TASLAK'ta teklif tarihinden,
    /// GÖNDERİLDİ ve REVİZYONDA'da son gönderim tarihinden (geçerli sürümün; spec 0008 Req 3, 4) önce
    /// olamaz — aynı gün olabilir. Uygunsa <c>null</c>.
    /// </summary>
    public QuoteTransitionDateError? CheckTransitionDate(DateOnly date, DateOnly today)
    {
        if (date > today)
        {
            return QuoteTransitionDateError.Future;
        }

        if (
            Status is QuoteStatus.Sent or QuoteStatus.Revised
            && LastSentDate is { } sentDate
            && date < sentDate
        )
        {
            return QuoteTransitionDateError.BeforeSentDate;
        }

        return date < CurrentRevision.QuoteDate ? QuoteTransitionDateError.BeforeQuoteDate : null;
    }

    /// <summary>Revizyon açma tarihinin tek kuralı (plan 0008 A-5): bugünden ileri olamaz.</summary>
    public static QuoteTransitionDateError? CheckRevisionOpenDate(DateOnly date, DateOnly today) =>
        date > today ? QuoteTransitionDateError.Future : null;

    /// <summary>
    /// TASLAK → GÖNDERİLDİ (Req 1): gönderim tarihi saklanır, R0 donar. REVİZYONDA teklifte
    /// <see cref="SendRevision"/> ile aynıdır.
    /// </summary>
    public void Send(DateOnly sentDate, DateTimeOffset now)
    {
        if (Status == QuoteStatus.Revised)
        {
            SendRevision(sentDate, now);
            return;
        }

        EnsureTransition(QuoteStatus.Sent, sentDate, now);
        CurrentRevision.MarkSent(sentDate);
        SentDate = sentDate;
        Status = QuoteStatus.Sent;
        UpdatedAt = now;
    }

    /// <summary>
    /// GÖNDERİLDİ → REVİZYONDA (spec 0008 Req 1): son gönderilmiş sürümün kopyası olarak R(n+1) taslağı
    /// açılır; numara teklif içinde boşluksuz artar. Geçerli sürüm ve tutar değişmez.
    /// <paramref name="date"/> yalnız "bugünden ileri olamaz" diye denetlenir; saklanmaz ve başka kuralda
    /// kullanılmaz (plan 0008 A-5).
    /// </summary>
    public void OpenRevision(DateOnly date, DateTimeOffset now)
    {
        if (!QuoteTransition.IsAllowed(Status, QuoteStatus.Revised))
        {
            throw new InvalidOperationException("Bu durum geçişi tanımlı değil.");
        }

        if (CheckRevisionOpenDate(date, OrganizationClock.Today(now)) is not null)
        {
            throw new ArgumentOutOfRangeException(nameof(date), "Geçiş tarihi kurala uymuyor.");
        }

        _revisions.Add(QuoteRevision.CopyOf(CurrentRevision, LatestRevision.RevisionNo + 1, now));
        Status = QuoteStatus.Revised;
        UpdatedAt = now;
    }

    /// <summary>
    /// REVİZYONDA teklifin taslak sürümünü düzenler (spec 0008 Req 2): yalnız konu, tutar, geçerlilik
    /// tarihi ve not. Teklif tarihi teklif düzeyindedir: farklı bir değer reddedilir. Arama anahtarı geçerli
    /// sürümün konusunda kalır (Req 12).
    /// </summary>
    public void UpdateRevision(QuoteContent content, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (DraftRevision is not { } draft)
        {
            throw new InvalidOperationException(
                "Yalnız REVİZYONDA teklifin taslak sürümü düzenlenir."
            );
        }

        if (content.QuoteDate != draft.QuoteDate)
        {
            throw new ArgumentException(
                "Teklif tarihi revizyonda değiştirilemez.",
                nameof(content)
            );
        }

        draft.Apply(content, OrganizationClock.Today(now));
        UpdatedAt = now;
    }

    /// <summary>
    /// REVİZYONDA → GÖNDERİLDİ (spec 0008 Req 3): taslak sürüm gönderim tarihiyle donar ve geçerli sürüm
    /// olur. Tarih bugünden ileri ve önceki sürümün gönderim tarihinden önce olamaz (aynı gün olabilir).
    /// İlk gönderim tarihi (yaş) değişmez.
    /// </summary>
    public void SendRevision(DateOnly sentDate, DateTimeOffset now)
    {
        if (Status != QuoteStatus.Revised || DraftRevision is not { } draft)
        {
            throw new InvalidOperationException("Bu durum geçişi tanımlı değil.");
        }

        EnsureTransition(QuoteStatus.Sent, sentDate, now);
        draft.MarkSent(sentDate);
        CurrentRevisionNo = draft.RevisionNo;
        Status = QuoteStatus.Sent;
        RefreshSearchKey();
        UpdatedAt = now;
    }

    /// <summary>
    /// GÖNDERİLDİ → KAYBEDİLDİ (Req 2, BR-2): kayıp nedeni zorunlu; "diğer"de açıklama zorunlu.
    /// </summary>
    public void Lose(LossReason reason, string? note, DateOnly closedDate, DateTimeOffset now)
    {
        if (!Enum.IsDefined(reason))
        {
            throw new ArgumentOutOfRangeException(nameof(reason), "Kayıp nedeni geçersiz.");
        }

        var normalized = NormalizeClosingNote(note);
        if (reason == Quotes.LossReason.Other && normalized is null)
        {
            throw new ArgumentException("\"Diğer\" nedeninde açıklama zorunludur.", nameof(note));
        }

        EnsureTransition(QuoteStatus.Lost, closedDate, now);
        Close(QuoteStatus.Lost, reason, normalized, closedDate, now);
    }

    /// <summary>
    /// TASLAK, GÖNDERİLDİ ya da REVİZYONDA → VAZGEÇİLDİ (Req 3; spec 0008 Req 4): açıklama isteğe bağlı.
    /// REVİZYONDA'da taslak sürüm silinmez, gönderilmemiş olarak kalır.
    /// </summary>
    public void Abandon(string? note, DateOnly closedDate, DateTimeOffset now)
    {
        var normalized = NormalizeClosingNote(note);
        EnsureTransition(QuoteStatus.Abandoned, closedDate, now);
        Close(QuoteStatus.Abandoned, null, normalized, closedDate, now);
    }

    /// <summary>
    /// GÖNDERİLDİ ya da REVİZYONDA → KAZANILDI (spec 0011 Req 1–3): kazanma tarihi <see cref="ClosedDate"/>'te
    /// saklanır (plan R3); bugünden ileri ve geçerli (son gönderilmiş) sürümün gönderim tarihinden önce
    /// olamaz. REVİZYONDA'da taslak sürüm silinmez, gönderilmemiş olarak kalır. İşin açılması bu teklifin
    /// değil Jobs modülünün işidir (yasak 5).
    /// </summary>
    public void Win(DateOnly wonDate, DateTimeOffset now)
    {
        EnsureTransition(QuoteStatus.Won, wonDate, now);
        Close(QuoteStatus.Won, null, null, wonDate, now);
    }

    private void Close(
        QuoteStatus status,
        LossReason? reason,
        string? note,
        DateOnly closedDate,
        DateTimeOffset now
    )
    {
        ClosedDate = closedDate;
        LossReason = reason;
        ClosingNote = note;
        Status = status;
        UpdatedAt = now;
    }

    /// <summary>Son savunma: asıl kullanıcı denetimi Application kurallarındadır.</summary>
    private void EnsureTransition(QuoteStatus target, DateOnly date, DateTimeOffset now)
    {
        if (!QuoteTransition.IsAllowed(Status, target))
        {
            throw new InvalidOperationException("Bu durum geçişi tanımlı değil.");
        }

        if (CheckTransitionDate(date, OrganizationClock.Today(now)) is not null)
        {
            throw new ArgumentOutOfRangeException(nameof(date), "Geçiş tarihi kurala uymuyor.");
        }
    }

    private static string? NormalizeClosingNote(string? note)
    {
        var normalized = QuoteTransition.NormalizeNote(note);
        if (normalized is { Length: > QuoteTransition.NoteMaxLength })
        {
            throw new ArgumentException("Açıklama çok uzun.", nameof(note));
        }

        return normalized;
    }

    private void Apply(Guid customerId, Guid assigneeUserId, DateTimeOffset now)
    {
        if (customerId == Guid.Empty)
        {
            throw new ArgumentException("Müşteri zorunludur.", nameof(customerId));
        }

        if (assigneeUserId == Guid.Empty)
        {
            throw new ArgumentException("Sorumlu zorunludur.", nameof(assigneeUserId));
        }

        CustomerId = customerId;
        AssigneeUserId = assigneeUserId;
        RefreshSearchKey();
        UpdatedAt = now;
    }

    /// <summary>Arama anahtarı: numara + geçerli sürümün konusu (spec 0008 Req 12).</summary>
    private void RefreshSearchKey() =>
        SearchKey = string.Join(
            '\n',
            CustomerText.Fold(Number),
            CustomerText.Fold(CurrentRevision.Subject)
        );
}

/// <summary>
/// Açık teklifin yaşı (spec 0007, Req 9): gönderim tarihinden kurumun bugününe takvim günü farkı;
/// bugün gönderilen teklifin yaşı 0. Ortalama tam güne yarım yukarı (<c>AwayFromZero</c>) yuvarlanır.
/// </summary>
public static class QuoteAge
{
    public static int Days(DateOnly sentDate, DateOnly today) =>
        today.DayNumber - sentDate.DayNumber;

    /// <summary>Ortalama yaş; açık teklif yoksa <c>null</c> ("—").</summary>
    public static int? AverageDays(IEnumerable<DateOnly> sentDates, DateOnly today)
    {
        var ages = sentDates.Select(d => (decimal)Days(d, today)).ToList();
        return ages.Count == 0
            ? null
            : (int)Math.Round(ages.Sum() / ages.Count, 0, MidpointRounding.AwayFromZero);
    }
}
