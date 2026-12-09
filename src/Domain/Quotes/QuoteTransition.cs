namespace CompanyScorecard.Domain.Quotes;

/// <summary>Geçiş tarihinin neden kabul edilmediği (alan mesajı seçimi için; değer içermez).</summary>
public enum QuoteTransitionDateError
{
    /// <summary>Tarih kurumun bugününden ileri.</summary>
    Future = 1,

    /// <summary>TASLAK teklifte tarih teklif tarihinden önce.</summary>
    BeforeQuoteDate,

    /// <summary>GÖNDERİLDİ (ya da REVİZYONDA) teklifte tarih son gönderim tarihinden önce.</summary>
    BeforeSentDate,
}

/// <summary>
/// İzinli teklif geçişleri — tek kaynak (spec 0007, Req 4; spec 0009 CB-1): TASLAK → GÖNDERİLDİ,
/// TASLAK → VAZGEÇİLDİ, GÖNDERİLDİ → KAYBEDİLDİ, GÖNDERİLDİ → VAZGEÇİLDİ, GÖNDERİLDİ → REVİZYONDA,
/// REVİZYONDA → GÖNDERİLDİ, REVİZYONDA → KAYBEDİLDİ, REVİZYONDA → VAZGEÇİLDİ; spec 0011 (AC-3):
/// GÖNDERİLDİ → KAZANILDI, REVİZYONDA → KAZANILDI. Başka her çift geçersizdir; KAYBEDİLDİ,
/// VAZGEÇİLDİ ve KAZANILDI son durumlardır.
/// </summary>
public static class QuoteTransition
{
    /// <summary>Açıklamanın (kayıp/vazgeçme) üst sınırı (Req 2, 3).</summary>
    public const int NoteMaxLength = 500;

    private static readonly (QuoteStatus From, QuoteStatus To)[] Allowed =
    [
        (QuoteStatus.Draft, QuoteStatus.Sent),
        (QuoteStatus.Draft, QuoteStatus.Abandoned),
        (QuoteStatus.Sent, QuoteStatus.Lost),
        (QuoteStatus.Sent, QuoteStatus.Abandoned),
        (QuoteStatus.Sent, QuoteStatus.Revised),
        (QuoteStatus.Revised, QuoteStatus.Sent),
        (QuoteStatus.Revised, QuoteStatus.Lost),
        (QuoteStatus.Revised, QuoteStatus.Abandoned),
        (QuoteStatus.Sent, QuoteStatus.Won),
        (QuoteStatus.Revised, QuoteStatus.Won),
    ];

    public static IReadOnlyList<(QuoteStatus From, QuoteStatus To)> All => Allowed;

    public static bool IsAllowed(QuoteStatus from, QuoteStatus to) =>
        Array.IndexOf(Allowed, (from, to)) >= 0;

    /// <summary>Açıklama: yalnız kırpılır; boş kalırsa girilmemiş.</summary>
    public static string? NormalizeNote(string? note)
    {
        var trimmed = note?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
}
