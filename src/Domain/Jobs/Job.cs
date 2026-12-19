using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Customers;

namespace CompanyScorecard.Domain.Jobs;

/// <summary>
/// İş (sözleşme; spec 0011 Req 7, BR-4): kazanılan tekliften açılır, <c>İŞ-NNN</c> numarasını alır
/// (<see cref="JobNumber"/>), durumu AKTİF'tir. Sözleşme tutarı teklifin geçerli (son gönderilmiş)
/// sürümünün tutarıdır ve değişmez. Gelir planı satırları <see cref="Allocation"/> ile işle birlikte
/// üretilir; satır toplamı her zaman sözleşme tutarına eşittir (BR-6, değişmez 2). Bir teklif için en
/// fazla bir iş vardır (veritabanında benzersiz indeks). Spec 0031 (BR-5): AKTİF iş yalnız <see cref="Complete"/>
/// (tüm satırlar TAHSİL EDİLDİ) ya da <see cref="Cancel"/> (gerekçeyle) ile kapanır; kapanış bilgileri ve gerekçe bir
/// kez yazılır — kapalı işi değiştiren metot yoktur (veritabanı tetikleyicisi de reddeder, plan R3). Spec 0033:
/// süresiz aylık tekrarlı işte sözleşme tutarı o ana kadar planlanan satırların toplamıdır ve AKTİF işin planı
/// <see cref="ExtendOpenEnded"/> ile uzadıkça aynı adımda artar (BR-6, BR-14). Spec 0034: süresiz iş bir son ay seçilerek
/// <see cref="EndOpenEnded"/> ile sonlandırılır — son aydan sonraki satırlar silinir, sözleşme aynı adımda düşer, iş AKTİF
/// kalır, plan artık uzamaz ve kalan satırlar tahsil edilince 0031 kuralıyla tamamlanabilir. Spec 0036: iş teklifsiz,
/// doğrudan bir sözleşmeden de açılır (<see cref="OpenDirect"/>): kaynak teklif yoktur, konu ve sözleşme tarihi vardır;
/// sözleşme tarihi <see cref="WonDate"/>'te saklanır ve kazanma tarihinin rolünü üstlenir (plan R2). Plan tekliften açılan
/// işle aynı özel yoldan üretilir (plan R1).
/// </summary>
public sealed class Job : ITenantOwned
{
    /// <summary>İptal gerekçesinin (kırpılmış) üst sınırı (spec 0031 Req 5).</summary>
    public const int CancelReasonMaxLength = 500;

    /// <summary>Teklifsiz işin konusunun üst sınırı (teklif konusuyla aynı; spec 0036 Req 3).</summary>
    public const int SubjectMaxLength = 200;

    private readonly List<RevenueLine> _lines = [];

    private Job() { }

    public Guid Id { get; private set; }

    public Guid OrganizationId { get; private set; }

    /// <summary>Kurum içi sıra (sayaçtan).</summary>
    public int Sequence { get; private set; }

    /// <summary>Görünen numara (<see cref="JobNumber"/>); saklanır, değişmez.</summary>
    public string Number { get; private set; } = string.Empty;

    /// <summary>
    /// Arama anahtarı (spec 0012 Req 3, plan R6): katlanmış iş numarası (<c>İŞ-001</c> → <c>is-001</c>,
    /// <see cref="CustomerText.Fold"/>); arama metni de aynı katlamayla aranır.
    /// </summary>
    public string SearchKey { get; private set; } = string.Empty;

    /// <summary>Kaynak teklif; teklifsiz (doğrudan sözleşme) işte yok (spec 0036).</summary>
    public Guid? QuoteId { get; private set; }

    /// <summary>
    /// Yalnız teklifsiz işte: konu (<see cref="CustomerText.Normalize"/>, 1–200 karakter; spec 0036 Req 3). Tekliften
    /// açılan işin konusu teklifindedir.
    /// </summary>
    public string? Subject { get; private set; }

    /// <summary>Teklifsiz (doğrudan sözleşme) iş mi (spec 0036).</summary>
    public bool IsDirect => QuoteId is null;

    public Guid CustomerId { get; private set; }

    /// <summary>
    /// KDV hariç sözleşme tutarı, kuruşuyla: teklifin geçerli tutarı; aylık tekrarlıda geçerli tutar × ay
    /// sayısı (spec 0032 Req 2, BR-4); süresizde planlanan satırların toplamı, plan uzadıkça artar (spec 0033).
    /// </summary>
    public decimal ContractAmount { get; private set; }

    /// <summary>
    /// Yalnız süresiz aylık tekrarlıda: aylık bedel (açılışta teklifin geçerli tutarı; spec 0033 plan R1). Satırlardan
    /// okunmaz (kısmi tahsilat böler) ve sözleşme ÷ satır sayısı süresizde sabit değildir; diğer şablonlarda yok.
    /// </summary>
    public decimal? MonthlyAmount { get; private set; }

    /// <summary>
    /// Kazanma tarihi; teklifsiz işte sözleşme tarihi (spec 0036 Req 4, plan R2): başlangıç dönemi, elle dönemler ve
    /// tahsilat alt sınırı buna göredir.
    /// </summary>
    public DateOnly WonDate { get; private set; }

    public JobStatus Status { get; private set; }

    public AllocationTemplate Template { get; private set; }

    /// <summary>
    /// Açılıştaki satır sayısı: tek seferlikte 1, eşit taksitte taksit, aylık tekrarlıda ay sayısı, elle
    /// şablonda satır sayısı, süresizde ilk plandaki satır sayısı (kısmi tahsilat ve süresiz uzatma sonradan satır
    /// ekler; bu değer değişmez).
    /// </summary>
    public int Installments { get; private set; }

    public Period StartPeriod { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Kapanış günü (kurum takvimi; işlem günü, seçilmez — spec 0031 Req 10); AKTİF işte yok.</summary>
    public DateOnly? ClosedOn { get; private set; }

    /// <summary>Kapanış zamanı: sunucu saati (enjekte edilen <see cref="TimeProvider"/>); AKTİF işte yok.</summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>İşi kapatan kullanıcı; AKTİF işte yok.</summary>
    public Guid? ClosedBy { get; private set; }

    /// <summary>İptal gerekçesi (kırpılmış, en çok 500 karakter); yalnız İPTAL işte. Olay kaydına girmez (Req 11).</summary>
    public string? CancelReason { get; private set; }

    /// <summary>Yalnız sonlandırılmış süresiz işte: son ay (spec 0034 Req 4). Bir kez yazılır.</summary>
    public Period? EndedPeriod { get; private set; }

    /// <summary>Yalnız sonlandırılmış süresiz işte: sonlandırma günü (kurum takvimi; işlem günü).</summary>
    public DateOnly? EndedOn { get; private set; }

    /// <summary>Yalnız sonlandırılmış süresiz işte: sonlandıran kullanıcı.</summary>
    public Guid? EndedBy { get; private set; }

    /// <summary>İyimser kilit: PostgreSQL <c>xmin</c> (docs/conventions.md, Eşzamanlılık).</summary>
    public uint Version { get; private set; }

    /// <summary>
    /// Sonlandırılabilir mi (spec 0034 Req 1): AKTİF, süresiz aylık tekrarlı ve henüz sonlandırılmamış.
    /// </summary>
    public bool CanEnd =>
        Status == JobStatus.Active
        && Template == AllocationTemplate.RecurringOpenEnded
        && EndedPeriod is null;

    /// <summary>Plan satırları, dönem sırasıyla.</summary>
    public IReadOnlyList<RevenueLine> Lines => _lines;

    /// <summary>
    /// Kazanılan tekliften işi ve planını açar (tek seferlik ve eşit taksit için kısa yol):
    /// <see cref="OpenFromQuote(Guid, JobNumber, Guid, Guid, decimal, DateOnly, AllocationInput, DateTimeOffset)"/>.
    /// </summary>
    public static Job OpenFromQuote(
        Guid organizationId,
        JobNumber number,
        Guid quoteId,
        Guid customerId,
        decimal contractAmount,
        DateOnly wonDate,
        AllocationTemplate template,
        int? installments,
        Period startPeriod,
        DateTimeOffset now
    ) =>
        OpenFromQuote(
            organizationId,
            number,
            quoteId,
            customerId,
            contractAmount,
            wonDate,
            new AllocationInput(template, installments, startPeriod),
            now
        );

    /// <summary>
    /// Kazanılan tekliften işi ve planını açar (spec 0032). <paramref name="quoteAmount"/> teklifin geçerli
    /// tutarıdır; sözleşme tutarı plandan gelir (aylık tekrarlıda tutar × ay). Taksit sayısı = satır sayısı,
    /// başlangıç dönemi = ilk satırın dönemi (elle şablonda satırlar dönem sırasıyla). Dağıtım girdileri
    /// kurala uymuyorsa (asıl kullanıcı doğrulaması Application'dadır; bu son savunmadır) istisna atılır.
    /// </summary>
    public static Job OpenFromQuote(
        Guid organizationId,
        JobNumber number,
        Guid quoteId,
        Guid customerId,
        decimal quoteAmount,
        DateOnly wonDate,
        AllocationInput allocation,
        DateTimeOffset now
    )
    {
        if (quoteId == Guid.Empty)
        {
            throw new ArgumentException("Kaynak teklif zorunludur.", nameof(quoteId));
        }

        return Open(
            organizationId,
            number,
            quoteId,
            null,
            customerId,
            quoteAmount,
            wonDate,
            allocation,
            now
        );
    }

    /// <summary>
    /// Teklifsiz, doğrudan sözleşmeden işi ve planını açar (spec 0036 Req 6). <paramref name="amount"/> girilen tutardır
    /// ve teklifin geçerli tutarının yerini tutar (aylık tekrarlıda aylık bedel); sözleşme tutarı plandan gelir. Plan
    /// <see cref="OpenFromQuote(Guid, JobNumber, Guid, Guid, decimal, DateOnly, AllocationInput, DateTimeOffset)"/> ile
    /// aynı yoldan üretilir (plan R1); sözleşme ayı kazanma ayının rolündedir. Konu normalleştirilir (1–200); sözleşme
    /// tarihi kurumun bugününe göre <see cref="ContractDate"/> kuralına uymalı. Son savunmadır: asıl kullanıcı doğrulaması
    /// Application'dadır; kurala uymayan girdi istisnadır.
    /// </summary>
    public static Job OpenDirect(
        Guid organizationId,
        JobNumber number,
        Guid customerId,
        string? subject,
        decimal amount,
        DateOnly contractDate,
        AllocationInput allocation,
        DateTimeOffset now
    )
    {
        var normalized = CustomerText.Normalize(subject);
        if (normalized.Length is 0 or > SubjectMaxLength)
        {
            throw new ArgumentException("Konu 1–200 karakter olmalı.", nameof(subject));
        }

        if (ContractDate.Validate(contractDate, OrganizationClock.Today(now)) is not null)
        {
            throw new ArgumentOutOfRangeException(
                nameof(contractDate),
                "Sözleşme tarihi kurala uymuyor."
            );
        }

        return Open(
            organizationId,
            number,
            null,
            normalized,
            customerId,
            amount,
            contractDate,
            allocation,
            now
        );
    }

    /// <summary>
    /// İki açılışın ortak yolu (spec 0036 plan R1): dağıtım tek yerde (<see cref="Allocation.Plan(decimal, AllocationInput, DateOnly)"/>)
    /// hesaplanır; Σ satır = sözleşme tutarı koruyucusu her açılışta çalışır.
    /// </summary>
    private static Job Open(
        Guid organizationId,
        JobNumber number,
        Guid? quoteId,
        string? subject,
        Guid customerId,
        decimal quoteAmount,
        DateOnly wonDate,
        AllocationInput allocation,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(allocation);
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("Kurum kimliği boş olamaz.", nameof(organizationId));
        }

        if (customerId == Guid.Empty)
        {
            throw new ArgumentException("Müşteri zorunludur.", nameof(customerId));
        }

        var plan = Allocation.Plan(quoteAmount, allocation, wonDate);
        if (!plan.IsValid)
        {
            throw new ArgumentException("Dağıtım girdileri kurala uymuyor.", nameof(allocation));
        }

        if (plan.Lines.Sum(l => l.Amount) != plan.ContractAmount)
        {
            // Değişmez 2 (BR-6): satır toplamı sözleşme tutarına eşit olmayan iş açılmaz.
            throw new InvalidOperationException("Satır toplamı sözleşme tutarına eşit değil.");
        }

        var job = new Job
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = organizationId,
            Sequence = number.Sequence,
            Number = number.ToString(),
            SearchKey = CustomerText.Fold(number.ToString()),
            QuoteId = quoteId,
            Subject = subject,
            CustomerId = customerId,
            ContractAmount = plan.ContractAmount,
            MonthlyAmount =
                allocation.Template == AllocationTemplate.RecurringOpenEnded ? quoteAmount : null,
            WonDate = wonDate,
            Status = JobStatus.Active,
            Template = allocation.Template,
            Installments = plan.Lines.Count,
            StartPeriod = plan.Lines[0].Period,
            CreatedAt = now,
        };
        job._lines.AddRange(
            plan.Lines.Select(line => RevenueLine.Pending(organizationId, job.Id, line, now))
        );
        return job;
    }

    /// <summary>
    /// İptal gerekçesinin kuralı (spec 0031 Req 5, AC-5): kırpıldıktan sonra boş olamaz (yalnız boşluk boş sayılır)
    /// ve en çok 500 karakterdir. Uygunsa <c>null</c>.
    /// </summary>
    public static CancelReasonError? CheckReason(string? reason) =>
        RevenueLine.NormalizeNote(reason) switch
        {
            null => CancelReasonError.Missing,
            { Length: > CancelReasonMaxLength } => CancelReasonError.TooLong,
            _ => null,
        };

    /// <summary>
    /// İşi tamamlar (spec 0031 Req 1, 3; BR-5): yalnız AKTİF iş ve yalnız işin tüm satırları TAHSİL EDİLDİ iken.
    /// <paramref name="lines"/> işin tüm satırlarıdır. Kapanış günü, zamanı ve kapatan yazılır; satırlar
    /// değişmez. Kapalı iş, tahsil bekleyen satır, başka işin satırı ya da boş kullanıcı istisnadır (asıl
    /// kullanıcı denetimi Application'dadır; bu son savunmadır).
    /// </summary>
    public void Complete(
        IReadOnlyCollection<RevenueLine> lines,
        Guid userId,
        DateOnly today,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(lines);
        EnsureActive();
        if (Template == AllocationTemplate.RecurringOpenEnded && EndedPeriod is null)
        {
            // Spec 0033 Req 6 (plan A-3): sonlandırılmamış süresiz iş tamamlanamaz; sonlandırılmış iş 0031 kuralıyla
            // tamamlanır (spec 0034 Req 5).
            throw new InvalidOperationException("Süresiz iş tamamlanamaz.");
        }

        EnsureOwnLines(lines);
        if (lines.Any(l => l.Status != RevenueLineStatus.Collected))
        {
            throw new InvalidOperationException("Tahsil bekleyen satır varken iş tamamlanamaz.");
        }

        Close(JobStatus.Completed, null, userId, today, now);
    }

    /// <summary>
    /// İşi iptal eder (spec 0031 Req 1, 5, 6; BR-5): yalnız AKTİF iş, gerekçe zorunlu (kırpılmış 1–500). Satırlar
    /// silinmez ve değişmez (tutar, dönem, saklanan durum); tahsil edilmemiş satırlar İPTAL görünür
    /// (<see cref="RevenueLineState"/>, saklanmaz). Kapalı iş, kurala uymayan gerekçe ya da boş kullanıcı
    /// istisnadır.
    /// </summary>
    public void Cancel(string? reason, Guid userId, DateOnly today, DateTimeOffset now)
    {
        EnsureActive();
        if (CheckReason(reason) is not null)
        {
            throw new ArgumentException("İptal gerekçesi kurala uymuyor.", nameof(reason));
        }

        Close(JobStatus.Cancelled, RevenueLine.NormalizeNote(reason), userId, today, now);
    }

    /// <summary>
    /// Süresiz planın kayan ufku (spec 0033 Req 4, 5; BR-14): işin son satırının döneminden sonraki her ayı,
    /// <paramref name="currentMonth"/> + 11'e kadar, aylık bedelle ardışık BEKLİYOR satır olarak ekler ve sözleşme
    /// tutarını aynı adımda eklenenlerin toplamı kadar artırır (Σ satır = sözleşme; BR-6, değişmez 2). Kısmi tahsilatla
    /// bölünmüş satırlar aynı dönemdir: son dönem hesabını değiştirmez. Plan zaten ufku kapsıyorsa hiçbir şey değişmez
    /// (boş liste). Yalnız AKTİF süresiz iş; kapalı iş, başka şablon ya da bozulmuş değişmez istisnadır. Spec 0034 Req 5
    /// (BR-14): sonlandırılmış işin planı uzamaz (boş liste, hiçbir şey değişmez).
    /// </summary>
    /// <returns>Eklenen satırlar, dönem sırasıyla.</returns>
    public IReadOnlyList<RevenueLine> ExtendOpenEnded(Period currentMonth, DateTimeOffset now)
    {
        if (Template != AllocationTemplate.RecurringOpenEnded || MonthlyAmount is not { } monthly)
        {
            throw new InvalidOperationException("Yalnız süresiz aylık tekrarlı işin planı uzar.");
        }

        EnsureActive();
        if (EndedPeriod is not null)
        {
            return [];
        }

        if (_lines.Count == 0 || _lines.Sum(l => l.Amount) != ContractAmount)
        {
            // Değişmez 2 (BR-6): bozuk durumdan uzatılmaz.
            throw new InvalidOperationException("Satır toplamı sözleşme tutarına eşit değil.");
        }

        var horizon = currentMonth.AddMonths(Allocation.OpenEndedHorizonMonths);
        var last = _lines.Max(l => l.Period);
        var added = new List<RevenueLine>();
        for (var period = last.AddMonths(1); period <= horizon; period = period.AddMonths(1))
        {
            added.Add(
                RevenueLine.Pending(OrganizationId, Id, new AllocationLine(period, monthly), now)
            );
        }

        if (added.Count == 0)
        {
            return added;
        }

        _lines.AddRange(added);
        ContractAmount += monthly * added.Count;
        return added;
    }

    /// <summary>
    /// Sonlandırmada seçilebilecek son ay aralığı (spec 0034 Req 2): en erken, başlangıç dönemi ile tahsilat geçmişi olan
    /// son satırın döneminin büyüğü — tahsil edilmiş (bu işin satırları) ya da tahsilatı geri alınmış
    /// (<paramref name="lastReversedPeriod"/>: geri alma kaydı olan satırların en büyük dönemi; kayıt Collections'tadır);
    /// en geç kurumun bu ayı + 11 (planın ufku). Geçmiş ay seçilebilir.
    /// </summary>
    public EndPeriodBounds EndBounds(Period? lastReversedPeriod, Period currentMonth)
    {
        var history = _lines
            .Where(l => l.Status == RevenueLineStatus.Collected)
            .Select(l => (Period?)l.Period)
            .Append(lastReversedPeriod)
            .Max();
        var earliest = history is { } last && last > StartPeriod ? last : StartPeriod;
        return new EndPeriodBounds(
            earliest,
            currentMonth.AddMonths(Allocation.OpenEndedHorizonMonths),
            history is not null
        );
    }

    /// <summary>Son ayın kuralı (spec 0034 Req 2): aralıkta değilse nedeni; uygunsa <c>null</c>.</summary>
    public static EndPeriodError? CheckEndPeriod(Period endPeriod, EndPeriodBounds bounds)
    {
        ArgumentNullException.ThrowIfNull(bounds);
        if (endPeriod < bounds.Earliest)
        {
            return bounds.EarliestFromCollections
                ? EndPeriodError.BeforeCollected
                : EndPeriodError.BeforeStart;
        }

        return endPeriod > bounds.Latest ? EndPeriodError.AfterLatest : null;
    }

    /// <summary>Son aydan sonraki dönemlerin satırları (sonlandırmada silinecekler; önizleme de bunları sayar).</summary>
    public IReadOnlyList<RevenueLine> LinesAfter(Period endPeriod) =>
        [.. _lines.Where(l => l.Period > endPeriod)];

    /// <summary>
    /// Süresiz işi sonlandırır (spec 0034 Req 4, 5; BR-5, BR-6): son aydan (<paramref name="endPeriod"/>) sonraki
    /// dönemlerin satırları plandan çıkar ve sözleşme tutarı aynı adımda silinenlerin toplamı kadar düşer (Σ satır =
    /// sözleşme, değişmez 2); son ay, sonlandırma günü ve sonlandıran yazılır. Son ay son satırın dönemiyse hiçbir satır
    /// silinmez, iş yine sonlandırılır. İş AKTİF kalır. Yalnız sonlandırılabilir iş (<see cref="CanEnd"/>);
    /// <paramref name="earliest"/> ≤ son ay ≤ <paramref name="latest"/>. Son savunmalar (asıl denetim Application'dadır):
    /// en erken sınır başlangıçtan ve tahsil edilmiş son satırdan önce olamaz; silinecek her satır BEKLİYOR olmalı —
    /// tahsil edilmiş satır plandan çıkmaz (aksi programlama hatasıdır, hiçbir şey değişmez).
    /// </summary>
    /// <returns>Silinen satırlar, dönem sırasıyla.</returns>
    public IReadOnlyList<RevenueLine> EndOpenEnded(
        Period endPeriod,
        Period earliest,
        Period latest,
        Guid userId,
        DateOnly today
    )
    {
        if (!CanEnd)
        {
            throw new InvalidOperationException("Bu iş sonlandırılamaz.");
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        if (
            earliest < StartPeriod
            || _lines.Any(l => l.Status == RevenueLineStatus.Collected && l.Period > earliest)
        )
        {
            throw new ArgumentException(
                "En erken son ay başlangıçtan ya da tahsil edilmiş son satırdan önce olamaz.",
                nameof(earliest)
            );
        }

        if (endPeriod < earliest || endPeriod > latest)
        {
            throw new ArgumentOutOfRangeException(nameof(endPeriod), "Son ay aralıkta değil.");
        }

        if (_lines.Count == 0 || _lines.Sum(l => l.Amount) != ContractAmount)
        {
            // Değişmez 2 (BR-6): bozuk durumdan sonlandırılmaz.
            throw new InvalidOperationException("Satır toplamı sözleşme tutarına eşit değil.");
        }

        var removed = _lines.Where(l => l.Period > endPeriod).OrderBy(l => l.Period).ToList();
        if (removed.Any(l => l.Status != RevenueLineStatus.Pending))
        {
            throw new InvalidOperationException("Tahsil edilmiş satır plandan çıkarılamaz.");
        }

        if (removed.Count == _lines.Count)
        {
            throw new InvalidOperationException("Sonlandırılan işte en az bir satır kalır.");
        }

        foreach (var line in removed)
        {
            _lines.Remove(line);
        }

        ContractAmount -= removed.Sum(l => l.Amount);
        EndedPeriod = endPeriod;
        EndedOn = today;
        EndedBy = userId;
        return removed;
    }

    private void EnsureActive()
    {
        if (Status != JobStatus.Active)
        {
            throw new InvalidOperationException("İş kapalı; durumu değiştirilemez.");
        }
    }

    private void EnsureOwnLines(IReadOnlyCollection<RevenueLine> lines)
    {
        if (lines.Count == 0 || lines.Any(l => l.JobId != Id))
        {
            throw new ArgumentException("Satırlar bu işin satırları değil.", nameof(lines));
        }
    }

    private void Close(
        JobStatus status,
        string? reason,
        Guid userId,
        DateOnly today,
        DateTimeOffset now
    )
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        Status = status;
        CancelReason = reason;
        ClosedOn = today;
        ClosedAt = now;
        ClosedBy = userId;
    }
}

/// <summary>
/// Sonlandırmada seçilebilecek son ay aralığı (spec 0034 Req 2). <see cref="EarliestFromCollections"/>: işin tahsilat
/// geçmişi var (en erken sınır onun dönemi ya da başlangıç dönemidir; mesaj seçimi için).
/// </summary>
public sealed record EndPeriodBounds(Period Earliest, Period Latest, bool EarliestFromCollections);

/// <summary>Son ayın neden kabul edilmediği (alan mesajı seçimi için; değer içermez).</summary>
public enum EndPeriodError
{
    /// <summary>Tahsilat geçmişi olan son satırın döneminden önce.</summary>
    BeforeCollected = 1,

    /// <summary>Başlangıç döneminden önce (tahsilat geçmişi yok).</summary>
    BeforeStart,

    /// <summary>Kurumun bu ayı + 11'den sonra.</summary>
    AfterLatest,
}

/// <summary>İptal gerekçesinin neden kabul edilmediği (alan mesajı seçimi için; değer içermez).</summary>
public enum CancelReasonError
{
    /// <summary>Gerekçe yok, boş ya da yalnız boşluk.</summary>
    Missing = 1,

    /// <summary>Gerekçe (kırpılmış) 500 karakterden uzun.</summary>
    TooLong,
}
