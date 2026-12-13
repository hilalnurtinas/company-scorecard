using CompanyScorecard.Application.Common.Documents;
using CompanyScorecard.Infrastructure.Documents;
using UglyToad.PdfPig;

namespace CompanyScorecard.Infrastructure.UnitTests.Documents;

/// <summary>
/// Spec 0027 — AC-1 (alanlar sırasıyla), AC-3 (filigran), AC-5 (isteğe bağlı satırlar yok; en uzun değerler tek A4
/// sayfası, taşma yok), AC-6 (Türkçe metin belgeden aynen okunur). Belge PdfPig ile okunur (ADR-0009).
/// </summary>
public sealed class QuotePdfRendererTests
{
    private static readonly MigraDocQuoteDocumentRenderer Renderer = new();

    // A4 dikey, punto cinsinden (PdfPig sayfa boyutu).
    private const double A4Width = 595.28;
    private const double A4Height = 841.89;

    private static QuoteDocument Sample(
        string? validUntil = "06.01.2027",
        string? note = "Montaj ve ilk yıl bakımı dahildir.",
        string subject = "Havuz ısı pompası",
        string amount = "₺195.000,00",
        string customer = "Meltem Turizm Ltd.",
        bool draft = false
    ) =>
        new(
            "Boreas Mühendislik A.Ş.",
            "TKF-2026-018",
            "R1",
            "07.12.2026",
            validUntil,
            customer,
            subject,
            amount,
            note,
            "13.12.2026",
            draft
        );

    private static (int Pages, string Text, PdfDocument Pdf) Open(QuoteDocument document)
    {
        var bytes = Renderer.Render(document);
        var pdf = PdfDocument.Open(bytes);
        // Filigran harfleri (96 pt) gövde metnine katılmaz; ayrıca okunur (Watermark).
        var text = string.Join(
            "\n",
            pdf.GetPages()
                .Select(p =>
                    string.Join(
                        " ",
                        p.GetWords()
                            .Where(w => w.Letters.All(l => l.PointSize < 50))
                            .Select(w => w.Text)
                    )
                )
        );
        return (pdf.NumberOfPages, text, pdf);
    }

    private static string Watermark(PdfDocument pdf, int page = 1) =>
        string.Concat(pdf.GetPage(page).Letters.Where(l => l.PointSize >= 50).Select(l => l.Value));

    /// <summary>Filigran dışındaki her harf sayfanın içinde (sağdan, alttan taşma yok).</summary>
    private static void LettersInsidePage(PdfDocument pdf)
    {
        foreach (var page in pdf.GetPages())
        {
            page.Width.ShouldBe(A4Width, 1);
            page.Height.ShouldBe(A4Height, 1);
            foreach (var letter in page.Letters.Where(l => l.PointSize < 50))
            {
                letter.BoundingBox.Left.ShouldBeGreaterThanOrEqualTo(0);
                letter.BoundingBox.Right.ShouldBeLessThanOrEqualTo(A4Width);
                letter.BoundingBox.Bottom.ShouldBeGreaterThanOrEqualTo(0);
            }
        }
    }

    private static string Squash(string text) =>
        text.Replace(" ", "", StringComparison.Ordinal).Replace("\n", "", StringComparison.Ordinal);

    // Spec 0027 Req 7: en kötü başlık — kurum adı, konu ve unvan 200 karakter (alan sınırları), en büyük tutar.
    // Varsayılan harf 'W': gömülü Inter'de en geniş Latin/Türkçe harf (Ğ, Ş, M'den geniş; review 2 M-1). ‰, ‱, Ǳ
    // gibi simgeler daha geniştir; tek sayfa garantisi Latin/Türkçe harflerle ölçülür.
    private static QuoteDocument Worst(string note, bool draft = true, char letter = 'W') =>
        Sample(
            subject: new string(letter, 200),
            note: note,
            amount: "₺999.999.999.999,99",
            customer: new string(letter, 200),
            draft: draft
        ) with
        {
            OrganizationName = new string(letter, 200),
        };

    [Fact]
    public void Renders_fields_in_order()
    {
        var (pages, text, pdf) = Open(Sample());
        using var _ = pdf;
        pages.ShouldBe(1);
        string[] order =
        [
            "BOREAS",
            "TEKLİF",
            "TKF-2026-018",
            "R1",
            "Teklif tarihi",
            "07.12.2026",
            "Geçerlilik tarihi",
            "06.01.2027",
            "Müşteri",
            "Meltem Turizm Ltd.",
            "Konu",
            "Havuz ısı pompası",
            "Tutar",
            "₺195.000,00",
            "KDV hariç",
            "NOT",
            "Montaj ve ilk yıl bakımı dahildir.",
            "Oluşturulma: 13.12.2026",
        ];
        var at = 0;
        foreach (var part in order)
        {
            var next = text.IndexOf(part, at, StringComparison.Ordinal);
            next.ShouldBeGreaterThanOrEqualTo(at, $"'{part}' sırasında değil:\n{text}");
            at = next + part.Length;
        }
        Watermark(pdf).ShouldBeEmpty();
    }

    [Fact]
    public void Optional_rows_are_omitted()
    {
        var (_, text, pdf) = Open(Sample(validUntil: null, note: null));
        using var _ = pdf;
        text.ShouldNotContain("Geçerlilik");
        text.ShouldNotContain("NOT");
    }

    [Fact]
    public void Draft_is_watermarked()
    {
        var (pages, text, pdf) = Open(Sample(draft: true));
        using var _ = pdf;
        pages.ShouldBe(1);
        Watermark(pdf).ShouldBe("TASLAK");
        text.ShouldNotContain("TASLAK");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Longest_values_fit_one_a4_page(bool spaced)
    {
        var subject = spaced
            ? string.Join(" ", Enumerable.Repeat("Türkçe konu", 19)).PadRight(200, 'ş')[..200]
            : new string('Ş', 200);
        var note = spaced
            ? string.Join(" ", Enumerable.Repeat("Uzun bir açıklama notu ğüşiöç", 70))[..2000]
            : new string('ğ', 2000);
        var (pages, text, pdf) = Open(
            Sample(
                subject: subject,
                note: note,
                amount: "₺999.999.999.999,99",
                customer: new string('Ç', 200),
                draft: true
            )
        );
        using var _ = pdf;
        pages.ShouldBe(1);
        LettersInsidePage(pdf);
        text.ShouldContain("₺999.999.999.999,99");
        text.ShouldNotContain("\u200B");
        Squash(text).ShouldContain(Squash(note));
    }

    [Theory]
    [InlineData('W')]
    [InlineData('Ğ')]
    [InlineData('Ş')]
    public void Forty_line_note_fits_one_page_under_the_longest_header(char letter)
    {
        // Belgede 40 görünen satır (kaymayan 48 karakterlik satırlar; spec Req 7 netleştirmesi), ≈2.000 karakter.
        var note = string.Join(
            "\n",
            Enumerable
                .Range(1, 40)
                .Select(i => $"{i}. madde ödeme koşulu teslim süresi garanti şartı montaj"[..48])
        );

        var (pages, text, pdf) = Open(Worst(note, letter: letter));
        using var _ = pdf;
        pages.ShouldBe(1);
        LettersInsidePage(pdf);
        text.ShouldContain("40. madde");
        text.ShouldContain("Sayfa 1 / 1");
    }

    [Fact]
    public void Consecutive_blank_note_lines_collapse()
    {
        MigraDocQuoteDocumentRenderer
            .NoteLines("a\r\n\n \n\t\nb\n\nc")
            .ShouldBe(["a", "", "b", "", "c"]);
        var (pages, text, pdf) = Open(Sample(note: "Başı" + new string('\n', 1500) + "Sonu"));
        using var _ = pdf;
        pages.ShouldBe(1);
        text.ShouldContain("Sonu");
    }

    [Fact]
    public void Note_longer_than_forty_lines_overflows_with_footer_and_watermark_on_every_page()
    {
        var note = string.Join("\n", Enumerable.Range(1, 90).Select(i => $"{i}. satır"));

        var (pages, text, pdf) = Open(Worst(note));
        using var _ = pdf;
        pages.ShouldBe(2);
        LettersInsidePage(pdf);
        text.ShouldContain("90. satır");
        text.ShouldContain("Sayfa 1 / 2");
        text.ShouldContain("Sayfa 2 / 2");
        Watermark(pdf, 1).ShouldBe("TASLAK");
        Watermark(pdf, 2).ShouldBe("TASLAK");
    }

    [Fact]
    public void Iban_and_email_in_note_are_copied_verbatim()
    {
        const string iban = "TR330006100519786457841326";
        const string email = "muhasebe.departmani@boreas-muhendislik.example";
        var (_, text, pdf) = Open(Sample(note: $"Ödeme: {iban}\nFatura: {email}"));
        using var _ = pdf;
        text.ShouldContain(iban);
        text.ShouldContain(email);
        text.ShouldNotContain("\u200B");
    }

    [Fact]
    public void Turkish_text_is_extractable()
    {
        var (_, text, pdf) = Open(
            Sample(
                customer: "Çağrı Işıklı İnşaat Ürün Şti.",
                subject: "Güneş paneli değişimi — ÇĞIİÖŞÜ çğıiöşü"
            )
        );
        using var _ = pdf;
        text.ShouldContain("Çağrı Işıklı İnşaat Ürün Şti.");
        text.ShouldContain("Güneş paneli değişimi — ÇĞIİÖŞÜ çğıiöşü");
        text.ShouldContain("BOREAS MÜHENDİSLİK A.Ş.");
    }
}
