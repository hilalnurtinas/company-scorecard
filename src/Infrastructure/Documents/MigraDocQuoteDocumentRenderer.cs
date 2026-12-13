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

        var org = section.AddParagraph();
        AddWrapped(org, d.OrganizationName.ToUpper(TurkishCulture), 9, true, width.Point);
        org.Format.Font.Size = 9;
        org.Format.Font.Bold = true;
        org.Format.Font.Color = Muted;

        var title = section.AddParagraph("TEKLİF");
        title.Format.Font.Size = 22;
        title.Format.Font.Bold = true;
        title.Format.SpaceBefore = Unit.FromPoint(12);

        var number = section.AddParagraph($"{d.QuoteNumber} · {d.RevisionLabel}");
        number.Format.Font.Size = 10;
        number.Format.Font.Color = Muted;
        number.Format.SpaceAfter = Unit.FromPoint(8);
        number.Format.Borders.Bottom.Color = Rule;
        number.Format.Borders.Bottom.Width = Unit.FromPoint(0.75);
        number.Format.Borders.DistanceFromBottom = Unit.FromPoint(8);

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
        row.TopPadding = Unit.FromPoint(6);
        row.BottomPadding = Unit.FromPoint(6);
        row.VerticalAlignment = VerticalAlignment.Center;
        var label = row.Cells[0].AddParagraph("Tutar");
        label.Format.Font.Color = Muted;
        label.Format.LeftIndent = Unit.FromPoint(8);
        var value = row.Cells[1].AddParagraph();
        value.Format.Alignment = ParagraphAlignment.Right;
        value.Format.RightIndent = Unit.FromPoint(8);
        value.AddFormattedText(d.Amount, new Font { Size = 16, Bold = true });
        value.AddFormattedText("  KDV hariç", new Font { Size = 9, Color = Muted });

        if (d.Note is not null)
        {
            // Req 7: art arda boş satırlar teke iner; 40 satıra kadar not tek sayfaya sığar, uzunu taşar.
            var heading = section.AddParagraph("NOT");
            heading.Format.Font.Size = 8.5;
            heading.Format.Font.Bold = true;
            heading.Format.Font.Color = Muted;
            heading.Format.SpaceBefore = Unit.FromPoint(10);
            heading.Format.SpaceAfter = Unit.FromPoint(4);
            foreach (var line in NoteLines(d.Note))
            {
                var note = section.AddParagraph();
                AddWrapped(note, line, NoteFontSize, false, width.Point);
                note.Format.Font.Size = NoteFontSize;
                note.Format.LineSpacingRule = LineSpacingRule.Exactly;
                note.Format.LineSpacing = Unit.FromPoint(NoteLeading);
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
        row.TopPadding = Unit.FromPoint(2);
        row.BottomPadding = Unit.FromPoint(2);
        var dt = row.Cells[0].AddParagraph(label);
        dt.Format.Font.Color = Muted;
        dt.Format.Font.Size = FieldFontSize;
        var dd = row.Cells[1].AddParagraph();
        dd.Format.Font.Size = FieldFontSize;
        AddWrapped(dd, value, FieldFontSize, false, FieldValueWidth);
    }

    private const double FieldFontSize = 9.5;
    private const double NoteFontSize = 8;
    private const double NoteLeading = 9.2;

    /// <summary>Alan değeri sütununun yazı genişliği: 17 − 3,6 cm, hücre iç boşlukları düşülmüş.</summary>
    private static readonly double FieldValueWidth =
        Unit.FromCentimeter(17 - 3.6).Point - Unit.FromMillimeter(2.5).Point;

    private static readonly XGraphics Measure = XGraphics.CreateMeasureContext(
        new XSize(2000, 2000),
        XGraphicsUnit.Point,
        XPageDirection.Downwards
    );
    private static readonly Lock MeasureLock = new();

    /// <summary>Notun satırları: satır sonları birleşik, art arda boş satırlar teke indirilmiş (Req 7).</summary>
    public static IReadOnlyList<string> NoteLines(string note)
    {
        var lines = new List<string>();
        foreach (var line in note.ReplaceLineEndings("\n").Split('\n'))
        {
            var blank = string.IsNullOrWhiteSpace(line);
            if (blank && lines.Count > 0 && string.IsNullOrWhiteSpace(lines[^1]))
                continue;
            lines.Add(blank ? "" : line);
        }
        return lines;
    }

    /// <summary>
    /// Metni paragrafa yazar. MigraDoc yalnız boşlukta kaydırır: satır genişliğini aşan boşluksuz bir dizi (ör.
    /// 200 karakterlik tek kelime) ölçülerek sığan parçalara bölünür ve araya satır sonu konur. Satıra sığan
    /// dizilere (IBAN, e-posta) hiçbir şey eklenmez; metne görünmez karakter girmez (Req 7; review 1 M-2).
    /// </summary>
    private static void AddWrapped(
        Paragraph paragraph,
        string text,
        double size,
        bool bold,
        double width
    )
    {
        var font = new XFont(
            EmbeddedFontResolver.FamilyName,
            size,
            bold ? XFontStyleEx.Bold : XFontStyleEx.Regular
        );
        var limit = width * 0.97;
        var tokens = text.Split(' ');
        for (var i = 0; i < tokens.Length; i++)
        {
            if (i > 0)
                paragraph.AddText(" ");
            var token = tokens[i];
            if (Width(token, font) <= limit)
            {
                paragraph.AddText(token);
                continue;
            }
            var start = 0;
            for (var end = 1; end <= token.Length; end++)
            {
                if (end == token.Length || Width(token[start..(end + 1)], font) > limit)
                {
                    paragraph.AddText(token[start..end]);
                    if (end < token.Length)
                        paragraph.AddLineBreak();
                    start = end;
                }
            }
        }
    }

    private static double Width(string text, XFont font)
    {
        lock (MeasureLock)
        {
            return Measure.MeasureString(text, font).Width;
        }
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
