using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Customers;

namespace CompanyScorecard.Domain.Quotes;

/// <summary>
/// Teklifin sürümü (R0, R1, …). Gönderilmiş sürümler salt eklemedir; TASLAK teklifin sürümü (R0) ve
/// revizyon taslağı gönderilene kadar düzenlenir (docs/domain.md değişmez 3, spec 0006 Req 4, spec 0008
/// Req 6): <see cref="SentDate"/> dolduktan sonra değiştiren yol yoktur. Konu ve not kişisel bilgi
/// içerebilir: hiçbir istisna mesajı değerleri içermez (KVKK, Req 11; spec 0008 Req 14).
/// </summary>
public sealed class QuoteRevision : ITenantOwned
{
    public const int InitialRevisionNo = 0;
    public const int SubjectMaxLength = 200;
    public const int NoteMaxLength = 2000;

    private QuoteRevision() { }

    public Guid Id { get; private set; }

    public Guid OrganizationId { get; private set; }

    public Guid QuoteId { get; private set; }

    public int RevisionNo { get; private set; }

    public string Subject { get; private set; } = string.Empty;

    /// <summary>KDV hariç tutar, kuruşuyla (<c>numeric(18,2)</c>).</summary>
    public decimal Amount { get; private set; }

    public DateOnly QuoteDate { get; private set; }

    public DateOnly? ValidUntil { get; private set; }

    public string? Note { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Gönderim tarihi (kurum takvimi); gönderilmemiş sürümde yok. Dolduğu anda sürüm donar (spec 0008
    /// Req 3, 6).
    /// </summary>
    public DateOnly? SentDate { get; private set; }

    /// <summary>Sürüm gönderilmiş (donmuş) mu.</summary>
    public bool IsSent => SentDate is not null;

    /// <summary>Görünen sürüm etiketi: <c>R0</c>.</summary>
    public string Label => LabelOf(RevisionNo);

    /// <summary>Sürüm numarasının görünen etiketi: <c>R2</c>.</summary>
    public static string LabelOf(int revisionNo) =>
        "R" + revisionNo.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Konu: kırpma ve ardışık boşluk düzeltmesi (müşteri kartıyla aynı kural).</summary>
    public static string NormalizeSubject(string? subject) => CustomerText.Normalize(subject);

    /// <summary>Not: yalnız kırpılır (satır sonları korunur); boş kalırsa girilmemiş.</summary>
    public static string? NormalizeNote(string? note)
    {
        var trimmed = note?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    internal static QuoteRevision CreateInitial(
        Guid organizationId,
        Guid quoteId,
        QuoteContent content,
        DateOnly today,
        DateTimeOffset now
    )
    {
        var revision = new QuoteRevision
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = organizationId,
            QuoteId = quoteId,
            RevisionNo = InitialRevisionNo,
            CreatedAt = now,
        };
        revision.Apply(content, today);
        return revision;
    }

    /// <summary>
    /// Revizyon taslağı (spec 0008 Req 1): <paramref name="source"/>'un (son gönderilmiş sürüm) konu,
    /// tutar, teklif tarihi, geçerlilik tarihi ve notunun kopyası; gönderilmemiştir.
    /// </summary>
    internal static QuoteRevision CopyOf(
        QuoteRevision source,
        int revisionNo,
        DateTimeOffset now
    ) =>
        new()
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = source.OrganizationId,
            QuoteId = source.QuoteId,
            RevisionNo = revisionNo,
            Subject = source.Subject,
            Amount = source.Amount,
            QuoteDate = source.QuoteDate,
            ValidUntil = source.ValidUntil,
            Note = source.Note,
            CreatedAt = now,
        };

    /// <summary>Sürümü gönderim tarihiyle dondurur; gönderilmiş sürüm yeniden gönderilemez.</summary>
    internal void MarkSent(DateOnly sentDate)
    {
        EnsureNotSent();
        SentDate = sentDate;
    }

    /// <summary>
    /// Alanları düzeltir ve sınırları denetler. Asıl kullanıcı doğrulaması Application'daki
    /// doğrulayıcıdadır; buradaki istisna son savunmadır.
    /// </summary>
    internal void Apply(QuoteContent content, DateOnly today)
    {
        EnsureNotSent();
        var subject = NormalizeSubject(content.Subject);
        if (subject.Length is 0 or > SubjectMaxLength)
        {
            throw new ArgumentException("Konu 1–200 karakter olmalı.", nameof(content));
        }

        var note = NormalizeNote(content.Note);
        if (note is { Length: > NoteMaxLength })
        {
            throw new ArgumentException("Not çok uzun.", nameof(content));
        }

        if (content.QuoteDate > today)
        {
            throw new ArgumentException("Teklif tarihi bugünden ileri olamaz.", nameof(content));
        }

        if (content.ValidUntil is { } validUntil && validUntil < content.QuoteDate)
        {
            throw new ArgumentException(
                "Geçerlilik tarihi teklif tarihinden önce olamaz.",
                nameof(content)
            );
        }

        Subject = subject;
        Amount = content.Amount.Value;
        QuoteDate = content.QuoteDate;
        ValidUntil = content.ValidUntil;
        Note = note;
    }

    /// <summary>Salt ekleme, katman a (spec 0008 Req 6): gönderilmiş sürüm değişmez.</summary>
    private void EnsureNotSent()
    {
        if (IsSent)
        {
            throw new InvalidOperationException("Gönderilmiş sürüm değiştirilemez.");
        }
    }
}

/// <summary>Teklif sürümünün düzenlenebilir içeriği (oluşturma ve TASLAK düzenleme ortak).</summary>
public sealed record QuoteContent(
    string Subject,
    QuoteAmount Amount,
    DateOnly QuoteDate,
    DateOnly? ValidUntil,
    string? Note
);

/// <summary>Sürümün görünen durumu (spec 0008 Req 4, 11): gönderildi · taslak · gönderilmedi.</summary>
public enum QuoteRevisionState
{
    /// <summary>Gönderilmiş, donmuş sürüm.</summary>
    Sent = 1,

    /// <summary>Gönderilmemiş, düzenlenebilir sürüm (TASLAK teklifin R0'ı ya da revizyon taslağı).</summary>
    Draft,

    /// <summary>Teklif kapandığında gönderilmeden kalan sürüm; salt okunur.</summary>
    Unsent,
}

public static class QuoteRevisionStates
{
    /// <summary>Gönderim tarihi varsa gönderildi; yoksa teklif kapalıysa gönderilmedi, değilse taslak.</summary>
    public static QuoteRevisionState Of(QuoteStatus quoteStatus, DateOnly? sentDate) =>
        sentDate is not null ? QuoteRevisionState.Sent
        : Array.IndexOf(QuoteStatuses.Closed, quoteStatus) >= 0 ? QuoteRevisionState.Unsent
        : QuoteRevisionState.Draft;
}
