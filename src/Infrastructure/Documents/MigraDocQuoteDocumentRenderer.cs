using CompanyScorecard.Application.Common.Documents;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Drawing;

namespace CompanyScorecard.Infrastructure.Documents;

/// <summary>
/// Teklif sürümünün PDF'i (spec 0027 Req 3–7, mockup 0027 <c>#belge-gonderildi</c>, <c>#belge-taslak</c>): A4 dikey,
/// sırasıyla kurum adı, "TEKLİF", numara · sürüm, teklif tarihi, (geçerlilik), müşteri, konu, tutar kutusu
/// ("KDV hariç"), (not), alt bilgi. Uzun metin kelime içinde de kaydırılır; en uzun değerler tek sayfaya sığar.
/// Gönderilmemiş sürümde içeriğin altına çapraz "TASLAK" filigranı çizilir. Hiçbir şey loglanmaz (Req 11).
/// </summary>
public sealed class MigraDocQuoteDocumentRenderer : IQuoteDocumentRenderer
{
    private const string WatermarkText = "TASLAK";
    private static readonly Color Ink = new(0x11, 0x18, 0x27);
    private static readonly Color Muted = new(0x6b, 0x72, 0x80);
    private static readonly Color Rule = new(0xd1, 0xd5, 0xdb);

    public byte[] Render(QuoteDocument document)
    {
        EmbeddedFontResolver.EnsureRegistered();
        var renderer = new PdfDocumentRenderer { Document = Build(document) };
        renderer.RenderDocument();
        var pdf = renderer.PdfDocument;
        pdf.Info.Title = $"Teklif {document.QuoteNumber} {document.RevisionLabel}";
        if (document.IsDraft)
        {
            foreach (var page in pdf.Pages)
            {
                using var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Prepend);
                DrawWatermark(gfx, page.Width.Point, page.Height.Point);
            }
        }
        using var output = new MemoryStream();
        pdf.Save(output, false);
        return output.ToArray();
    }

    private static Document Build(QuoteDocument d)
    {
        var doc = new Document();
        var normal = doc.Styles[StyleNames.Normal]!;
        normal.Font.Name = EmbeddedFontResolver.FamilyName;
        normal.Font.Size = 10;
        normal.Font.Color = Ink;

        var section = doc.AddSection();
        var setup = section.PageSetup;
        setup.PageFormat = PageFormat.A4;
        setup.Orientation = Orientation.Portrait;
        setup.TopMargin = Unit.FromCentimeter(2);
        setup.BottomMargin = Unit.FromCentimeter(2.2);
        setup.LeftMargin = Unit.FromCentimeter(2);
        setup.RightMargin = Unit.FromCentimeter(2);
        setup.FooterDistance = Unit.FromCentimeter(1);
        var width = Unit.FromCentimeter(21 - 4);

        var org = section.AddParagraph(Breakable(d.OrganizationName.ToUpper(TurkishCulture)));
        org.Format.Font.Size = 10;
        org.Format.Font.Bold = true;
        org.Format.Font.Color = Muted;

        var title = section.AddParagraph("TEKLİF");
        title.Format.Font.Size = 22;
        title.Format.Font.Bold = true;
        title.Format.SpaceBefore = Unit.FromPoint(22);

        var number = section.AddParagraph($"{d.QuoteNumber} · {d.RevisionLabel}");
        number.Format.Font.Size = 10;
        number.Format.Font.Color = Muted;
        number.Format.SpaceAfter = Unit.FromPoint(12);
        number.Format.Borders.Bottom.Color = Rule;
        number.Format.Borders.Bottom.Width = Unit.FromPoint(0.75);
        number.Format.Borders.DistanceFromBottom = Unit.FromPoint(12);

        var fields = section.AddTable();
        fields.AddColumn(Unit.FromCentimeter(3.6));
        fields.AddColumn(width - Unit.FromCentimeter(3.6));
        AddField(fields, "Teklif tarihi", d.QuoteDate);
        if (d.ValidUntil is not null)
            AddField(fields, "Geçerlilik tarihi", d.ValidUntil);
        AddField(fields, "Müşteri", d.CustomerTitle);
        AddField(fields, "Konu", d.Subject);

        var amount = section.AddTable();
        amount.AddColumn(Unit.FromCentimeter(3.6));
        amount.AddColumn(width - Unit.FromCentimeter(3.6));
        var row = amount.AddRow();
        amount.SetEdge(0, 0, 2, 1, Edge.Box, BorderStyle.Single, Unit.FromPoint(0.75), Rule);
        row.TopPadding = Unit.FromPoint(10);
        row.BottomPadding = Unit.FromPoint(10);
        row.VerticalAlignment = VerticalAlignment.Center;
        var label = row.Cells[0].AddParagraph("Tutar");
        label.Format.Font.Color = Muted;
        label.Format.LeftIndent = Unit.FromPoint(8);
        var value = row.Cells[1].AddParagraph();
        value.Format.Alignment = ParagraphAlignment.Right;
        value.Format.RightIndent = Unit.FromPoint(8);
        value.AddFormattedText(d.Amount, new Font { Size = 16, Bold = true });
        value.AddFormattedText("  KDV hariç", new Font { Size = 9, Color = Muted });
        var spacer = section.AddParagraph();
        spacer.Format.SpaceAfter = Unit.FromPoint(4);

        if (d.Note is not null)
        {
            var heading = section.AddParagraph("NOT");
            heading.Format.Font.Size = 8.5;
            heading.Format.Font.Bold = true;
            heading.Format.Font.Color = Muted;
            heading.Format.SpaceBefore = Unit.FromPoint(14);
            heading.Format.SpaceAfter = Unit.FromPoint(4);
            foreach (var line in d.Note.ReplaceLineEndings("\n").Split('\n'))
            {
                var note = section.AddParagraph(Breakable(line));
                // 2.000 karakterlik not da tek sayfaya sığar (Req 7, AC-5): 8 pt, sabit satır aralığı.
                note.Format.Font.Size = 8;
                note.Format.LineSpacingRule = LineSpacingRule.Exactly;
                note.Format.LineSpacing = Unit.FromPoint(10.5);
            }
        }

        var footer = section.Footers.Primary.AddParagraph();
        footer.Format.Font.Size = 8;
        footer.Format.Font.Color = Muted;
        footer.Format.TabStops.AddTabStop(width, TabAlignment.Right);
        footer.AddText($"Oluşturulma: {d.CreatedOn}");
        footer.AddTab();
        footer.AddText("Sayfa ");
        footer.AddPageField();
        footer.AddText(" / ");
        footer.AddNumPagesField();
        return doc;
    }

    private static readonly System.Globalization.CultureInfo TurkishCulture =
        System.Globalization.CultureInfo.GetCultureInfo("tr-TR");

    private static void AddField(Table table, string label, string value)
    {
        var row = table.AddRow();
        row.TopPadding = Unit.FromPoint(3);
        row.BottomPadding = Unit.FromPoint(3);
        var dt = row.Cells[0].AddParagraph(label);
        dt.Format.Font.Color = Muted;
        row.Cells[1].AddParagraph(Breakable(value));
    }

    /// <summary>
    /// Boşluksuz uzun dizilerde satır kaydırma noktası: her 24 karakterde bir sıfır genişlikli boşluk (U+200B).
    /// MigraDoc yalnız boşlukta kaydırır; konu ya da not tek uzun kelimeyse sayfadan taşardı (Req 7).
    /// </summary>
    private static string Breakable(string text)
    {
        const int run = 24;
        var builder = new System.Text.StringBuilder(text.Length + text.Length / run);
        var since = 0;
        foreach (var ch in text)
        {
            since = char.IsWhiteSpace(ch) ? 0 : since + 1;
            if (since > run)
            {
                builder.Append('​');
                since = 1;
            }
            builder.Append(ch);
        }
        return builder.ToString();
    }

    private static void DrawWatermark(XGraphics gfx, double width, double height)
    {
        var font = new XFont(EmbeddedFontResolver.FamilyName, 96, XFontStyleEx.Bold);
        var brush = new XSolidBrush(XColor.FromArgb(48, 0xdc, 0x26, 0x26));
        var center = new XPoint(width / 2, height / 2);
        gfx.RotateAtTransform(-35, center);
        gfx.DrawString(WatermarkText, font, brush, center, XStringFormats.Center);
    }
}
