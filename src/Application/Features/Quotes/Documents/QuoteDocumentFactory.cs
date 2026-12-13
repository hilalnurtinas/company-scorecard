using System.Globalization;
using CompanyScorecard.Application.Common.Documents;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.Application.Features.Quotes.Documents;

/// <summary>
/// Teklif sürümünün PDF girdisi ve dosya adı (spec 0027 Req 3–8). Oturumlu indirme (spec 0027) ve müşteri sayfası
/// (spec 0029) aynı belgeyi bu yardımcıyla üretir (plan 0029 R4). Hesap yok, yalnız biçim.
/// </summary>
public static class QuoteDocumentFactory
{
    /// <summary>v1 tek para birimi (BR-15; plan 0027 R4): kurum ayarı gelince oradan okunur.</summary>
    public const string CurrencySymbol = "₺";

    private const string DateFormat = "dd.MM.yyyy";
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public static QuoteRevisionPdf Render(
        IQuoteDocumentRenderer renderer,
        string organizationName,
        QuoteView quote,
        QuoteRevisionView revision,
        TimeProvider timeProvider
    )
    {
        // Gönderilmemiş her sürüm taslaktır: TASLAK'ın R0'ı, REVİZYONDA'nın açık revizyonu, kapalı teklifin hiç
        // gönderilmemiş sürümü (spec 0027 Req 3; plan 0027 R2).
        var isDraft = revision.SentDate is null;
        var label = QuoteRevision.LabelOf(revision.RevisionNo);
        var document = new QuoteDocument(
            organizationName,
            quote.Number,
            label,
            Date(revision.QuoteDate),
            revision.ValidUntil is { } validUntil ? Date(validUntil) : null,
            quote.CustomerTitle,
            revision.Subject,
            Amount(revision.Amount),
            string.IsNullOrWhiteSpace(revision.Note) ? null : revision.Note,
            Date(OrganizationClock.Today(timeProvider)),
            isDraft
        );
        var fileName = $"{quote.Number}-{label}{(isDraft ? "-TASLAK" : "")}.pdf";
        return new QuoteRevisionPdf(renderer.Render(document), fileName);
    }

    private static string Date(DateOnly date) =>
        date.ToString(DateFormat, CultureInfo.InvariantCulture);

    /// <summary>Sembollü, kuruşlu tam tutar (spec 0027 Req 5): <c>₺1.250.000,50</c>.</summary>
    public static string Amount(decimal amount) => CurrencySymbol + amount.ToString("N2", Turkish);
}

/// <summary>Belge baytları ve dosya adı: <c>TKF-2026-014-R1.pdf</c>, taslakta <c>…-R1-TASLAK.pdf</c>.</summary>
public sealed record QuoteRevisionPdf(byte[] Content, string FileName);
