namespace CompanyScorecard.Application.Common.Documents;

/// <summary>
/// Teklif sürümünün tek sayfalık A4 PDF'ini çizer (spec 0027, ADR-0009). PDF kütüphanesi yalnız
/// Infrastructure'dadır (mimari yasak 2); Application yalnız bu arayüzü görür. Çizici hiçbir şey loglamaz
/// (spec 0027 Req 11) ve hesap yapmaz: girdideki metinleri olduğu gibi yerleştirir.
/// </summary>
public interface IQuoteDocumentRenderer
{
    byte[] Render(QuoteDocument document);
}

/// <summary>
/// Belgenin girdisi, düz ve biçimlenmiş değerlerle (spec 0027 Req 4–6). Tarihler <c>GG.AA.YYYY</c>,
/// tutar sembollü ve kuruşlu tr-TR metnidir (<c>₺1.250.000,50</c>). <see cref="ValidUntil"/> ya da
/// <see cref="Note"/> yoksa o satır/bölüm çizilmez. <see cref="IsDraft"/>: sürüm gönderilmemiş, çapraz
/// "TASLAK" filigranı (Req 3). Belgede iletişim bilgisi, sorumlu, durum alanı bilerek yoktur (Req 6).
/// </summary>
public sealed record QuoteDocument(
    string OrganizationName,
    string QuoteNumber,
    string RevisionLabel,
    string QuoteDate,
    string? ValidUntil,
    string CustomerTitle,
    string Subject,
    string Amount,
    string? Note,
    string CreatedOn,
    bool IsDraft
);
