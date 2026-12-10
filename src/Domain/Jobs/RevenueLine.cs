using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Jobs;

/// <summary>Tahsilat girdisinin neden kabul edilmediği (alan mesajı seçimi için; değer içermez).</summary>
public enum CollectionError
{
    /// <summary>Tutar 0 ya da negatif.</summary>
    AmountNotPositive = 1,

    /// <summary>Tutar satır tutarından büyük.</summary>
    AmountExceedsLine,

    /// <summary>Tutarda ikiden fazla ondalık basamak.</summary>
    TooManyDecimals,

    /// <summary>Tahsilat tarihi bugünden ileri.</summary>
    DateInFuture,

    /// <summary>Tahsilat tarihi işin kazanma tarihinden önce.</summary>
    DateBeforeWon,

    /// <summary>Not 500 karakterden uzun.</summary>
    NoteTooLong,
}

/// <summary>Geri alma gerekçesinin neden kabul edilmediği (alan mesajı seçimi için; değer içermez).</summary>
public enum ReversalReasonError
{
    /// <summary>Gerekçe yok, boş ya da yalnız boşluk.</summary>
    Missing = 1,

    /// <summary>Gerekçe (kırpılmış) 500 karakterden uzun.</summary>
    TooLong,
}

/// <summary>
/// Gelir planı satırı (spec 0011 Req 7): işin bir döneme düşen planlı tutarı, kuruşuyla
/// (<c>numeric(18,2)</c>). İşle birlikte BEKLİYOR olarak oluşur; spec 0012'de tahsil edilir
/// (<see cref="Collect"/>): tam tahsilatta TAHSİL EDİLDİ olur, kısmi tahsilatta tutarı tahsil edilen tutara
/// iner ve kalan aynı dönemde yeni bir BEKLİYOR satıra geçer (BR-8) — işin satır toplamı değişmez (BR-6,
/// değişmez 2). GECİKTİ saklanmaz (BR-7, <see cref="RevenueLineState"/>). Spec 0013: tahsilat gerekçeyle
/// geri alınır (<see cref="ReverseCollection"/>); satır BEKLİYOR'a döner, bölünmüş satır birleşmez.
/// </summary>
public sealed class RevenueLine : ITenantOwned
{
    public const int NoteMaxLength = 500;

    public const int ReasonMaxLength = 500;

    public const decimal MinimumAmount = 0.01m;

    public const int MaxDecimals = 2;

    private RevenueLine() { }

    public Guid Id { get; private set; }

    public Guid OrganizationId { get; private set; }

    public Guid JobId { get; private set; }

    /// <summary>Oluşma sırası (veritabanı üretir): aynı dönemdeki bölünmüş satırları sıralar (Req 3).</summary>
    public long Sequence { get; private set; }

    public Period Period { get; private set; }

    public decimal Amount { get; private set; }

    public RevenueLineStatus Status { get; private set; }

    /// <summary>Tahsilat tarihi (kurum takvimi); gerçekleşme bu tarihin ayına yazılır (BR-9).</summary>
    public DateOnly? CollectedDate { get; private set; }

    /// <summary>Tahsilat notu (en çok 500 karakter; boşsa yok).</summary>
    public string? CollectedNote { get; private set; }

    /// <summary>Tahsilatı kaydeden kullanıcı.</summary>
    public Guid? CollectedBy { get; private set; }

    /// <summary>Kayıt zamanı: sunucu saati (enjekte edilen <see cref="TimeProvider"/>).</summary>
    public DateTimeOffset? CollectedAt { get; private set; }

    /// <summary>İyimser kilit: PostgreSQL <c>xmin</c> (docs/conventions.md, Eşzamanlılık).</summary>
    public uint Version { get; private set; }

    internal static RevenueLine Pending(
        Guid organizationId,
        Guid jobId,
        AllocationLine line,
        DateTimeOffset now
    ) => Pending(organizationId, jobId, line.Period, line.Amount, now);

    /// <summary>
    /// Tahsilat girdisinin kuralları (BR-8; spec 0012 Req 6): 0,01 ≤ tutar ≤ satır tutarı, en çok 2
    /// ondalık; kazanma tarihi ≤ tarih ≤ bugün (satırın döneminden önceki tarih erken ödemedir, kabul);
    /// not (kırpılmış) en çok 500 karakter. Kurala uymayan her alan için bir hata; uygunsa boş liste.
    /// </summary>
    public IReadOnlyList<CollectionError> CheckCollection(
        decimal amount,
        DateOnly date,
        string? note,
        DateOnly today,
        DateOnly wonDate
    )
    {
        var errors = new List<CollectionError>();
        if (amount <= 0)
        {
            errors.Add(CollectionError.AmountNotPositive);
        }
        else if (decimal.Round(amount, MaxDecimals) != amount)
        {
            errors.Add(CollectionError.TooManyDecimals);
        }
        else if (amount > Amount)
        {
            errors.Add(CollectionError.AmountExceedsLine);
        }

        if (date > today)
        {
            errors.Add(CollectionError.DateInFuture);
        }
        else if (date < wonDate)
        {
            errors.Add(CollectionError.DateBeforeWon);
        }

        if (NormalizeNote(note) is { Length: > NoteMaxLength })
        {
            errors.Add(CollectionError.NoteTooLong);
        }

        return errors;
    }

    /// <summary>
    /// Satırı tahsil eder (spec 0012 Req 8, 9). Tam tahsilatta (tutar = satır tutarı) satır TAHSİL EDİLDİ
    /// olur ve <c>null</c> döner. Kısmi tahsilatta bu satırın tutarı tahsil edilen tutara iner, satır TAHSİL
    /// EDİLDİ olur ve kalan (eski tutar − tahsil edilen; yuvarlama yok) aynı dönemde, aynı işte yeni bir
    /// BEKLİYOR satır olarak döner. Tahsil edilmiş satır ya da kurala uymayan girdi istisnadır (asıl
    /// kullanıcı doğrulaması Application'dadır; bu son savunmadır).
    /// </summary>
    public RevenueLine? Collect(
        decimal amount,
        DateOnly date,
        string? note,
        Guid userId,
        DateTimeOffset now,
        DateOnly today,
        DateOnly wonDate
    )
    {
        if (Status != RevenueLineStatus.Pending)
        {
            throw new InvalidOperationException("Satır zaten tahsil edilmiş.");
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        if (CheckCollection(amount, date, note, today, wonDate).Count > 0)
        {
            throw new ArgumentException("Tahsilat girdileri kurala uymuyor.", nameof(amount));
        }

        var remaining = Amount - amount;
        Amount = amount;
        Status = RevenueLineStatus.Collected;
        CollectedDate = date;
        CollectedNote = NormalizeNote(note);
        CollectedBy = userId;
        CollectedAt = now;
        return remaining > 0 ? Pending(OrganizationId, JobId, Period, remaining, now) : null;
    }

    /// <summary>
    /// Geri alma gerekçesinin kuralı (spec 0013 Req 2, AC-6): kırpıldıktan sonra boş olamaz (yalnız boşluk
    /// boş sayılır) ve en çok 500 karakterdir. Uygunsa <c>null</c>.
    /// </summary>
    public static ReversalReasonError? CheckReason(string? reason) =>
        NormalizeNote(reason) switch
        {
            null => ReversalReasonError.Missing,
            { Length: > ReasonMaxLength } => ReversalReasonError.TooLong,
            _ => null,
        };

    /// <summary>
    /// Tahsilatı geri alır (spec 0013 Req 3, 4; BR-7): yalnız TAHSİL EDİLDİ satırda. Satır BEKLİYOR olur
    /// (dönemi geçmişse GECİKTİ hesaplanır) ve tahsilat bilgileri (tarih, not, kaydeden, kayıt zamanı)
    /// satırdan kalkar; tutar, dönem ve iş değişmez — bölünmüş satır birleşmez, işin satır toplamı değişmez
    /// (BR-6, değişmez 2). Kırpılmış gerekçe, geri alınan tutar, tarih ve not salt ekleme geri alma kaydına
    /// geçer ve döner. Tahsil edilmemiş satır, boş kullanıcı ya da kurala uymayan gerekçe istisnadır (asıl
    /// kullanıcı doğrulaması Application'dadır; bu son savunmadır).
    /// </summary>
    public CollectionReversal ReverseCollection(string? reason, Guid userId, DateTimeOffset now)
    {
        if (Status != RevenueLineStatus.Collected || CollectedDate is not { } collectedDate)
        {
            throw new InvalidOperationException("Satır tahsil edilmemiş.");
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        if (CheckReason(reason) is not null)
        {
            throw new ArgumentException("Geri alma gerekçesi kurala uymuyor.", nameof(reason));
        }

        var reversal = CollectionReversal.Of(
            this,
            collectedDate,
            NormalizeNote(reason)!,
            userId,
            now
        );
        Status = RevenueLineStatus.Pending;
        CollectedDate = null;
        CollectedNote = null;
        CollectedBy = null;
        CollectedAt = null;
        return reversal;
    }

    /// <summary>Not kırpılır; boş kalırsa "girilmemiş" (<c>null</c>).</summary>
    public static string? NormalizeNote(string? note)
    {
        var trimmed = note?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private static RevenueLine Pending(
        Guid organizationId,
        Guid jobId,
        Period period,
        decimal amount,
        DateTimeOffset now
    ) =>
        new()
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = organizationId,
            JobId = jobId,
            Period = period,
            Amount = amount,
            Status = RevenueLineStatus.Pending,
        };
}
