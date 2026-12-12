using System.Text;
using CompanyScorecard.Application.Common.Import;
using CompanyScorecard.Infrastructure.Import;
using CompanyScorecard.TestSupport.Import;

namespace CompanyScorecard.Infrastructure.UnitTests.Import;

/// <summary>
/// Spec 0021 — AC-5 (makro, şifreli, bozuk, csv, sıkıştırma bombası, satır sınırı reddedilir), AC-6 (formül
/// değerlendirilmez), AC-7 (hücre türleri metin, boş satır atlanır); şablon (AC-1) okuyucuyla geri okunur.
/// </summary>
public sealed class OpenXmlSpreadsheetReaderTests
{
    private static readonly OpenXmlSpreadsheetReader Reader = new();

    private static SpreadsheetReadResult Read(byte[] bytes, SpreadsheetLimits? limits = null)
    {
        using var stream = new MemoryStream(bytes);
        return Reader.Read(stream, limits ?? SpreadsheetLimits.Default);
    }

    [Fact]
    public void Read_ValidFile_HeaderAndRowsAsText()
    {
        var bytes = XlsxBuilder.Build([
            ["Unvan", "Telefon", "Etiketler"],
            ["Altınoluk Otel", 5321234567L, "turizm, ege"],
            [null, null, null],
            [new XlsxInline("Bereket Un"), 0.5, true],
            ["Tarihli", new XlsxDate(new DateTime(2026, 3, 5)), false],
        ]);

        var result = Read(bytes);

        result.Rejection.ShouldBe(SpreadsheetRejection.None);
        result
            .Header!.Cells.Select(c => (c.Key, c.Value.Text))
            .ShouldBe([("A", "Unvan"), ("B", "Telefon"), ("C", "Etiketler")]);
        result.Rows.Select(r => r.RowNumber).ShouldBe([2, 4, 5]);
        result.Rows[0].Cells["B"].Text.ShouldBe("5321234567");
        result.Rows[0].Cells["C"].Text.ShouldBe("turizm, ege");
        result.Rows[1].Cells["A"].Text.ShouldBe("Bereket Un");
        result.Rows[1].Cells["B"].Text.ShouldBe("0.5");
        result.Rows[1].Cells["C"].Text.ShouldBe("DOĞRU");
        result.Rows[2].Cells["B"].Text.ShouldBe("05.03.2026");
        result.Rows[2].Cells["C"].Text.ShouldBe("YANLIŞ");
    }

    [Fact]
    public void Read_FormulaCell_FlaggedAndNotEvaluated_PrefixedTextIsText()
    {
        var bytes = XlsxBuilder.Build([
            ["Unvan", "E-posta"],
            [new XlsxFormula("HYPERLINK(\"http://x\",\"tıkla\")", "tıkla"), "=1+1"],
            ["+90 aaa", "@ali"],
        ]);

        var result = Read(bytes);

        result.Rejection.ShouldBe(SpreadsheetRejection.None);
        result.Rows[0].Cells["A"].ShouldBe(new SpreadsheetCell(string.Empty, true));
        result.Rows[0].Cells["B"].ShouldBe(new SpreadsheetCell("=1+1", false));
        result.Rows[1].Cells["A"].Text.ShouldBe("+90 aaa");
        result.Rows[1].Cells["B"].Text.ShouldBe("@ali");
    }

    [Fact]
    public void Read_MacroEnabled_Rejected()
    {
        var bytes = XlsxBuilder.WithMacro(
            XlsxBuilder.Build([
                ["Unvan"],
                ["A"],
            ])
        );

        Read(bytes).Rejection.ShouldBe(SpreadsheetRejection.MacroEnabled);
    }

    [Fact]
    public void Read_NotZipOrCorrupt_Rejected()
    {
        // CSV, şifreli Office dosyası (CFB imzası), boş dosya ve yarısı kesilmiş xlsx.
        var csv = Encoding.UTF8.GetBytes("Unvan;E-posta\nAltın;a@b.co\n");
        byte[] cfb = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0, 0, 0];
        var valid = XlsxBuilder.Build([
            ["Unvan"],
            ["A"],
        ]);
        var truncated = valid[..(valid.Length / 2)];

        foreach (var bytes in new[] { csv, cfb, Array.Empty<byte>(), truncated })
        {
            Read(bytes).Rejection.ShouldBe(SpreadsheetRejection.NotXlsx);
        }
    }

    [Fact]
    public void Read_CompressionBomb_Rejected()
    {
        var bytes = XlsxBuilder.WithBomb(
            XlsxBuilder.Build([
                ["Unvan"],
                ["A"],
            ]),
            60L * 1024 * 1024
        );

        bytes.Length.ShouldBeLessThan(5 * 1024 * 1024);
        Read(bytes).Rejection.ShouldBe(SpreadsheetRejection.TooLarge);
    }

    [Fact]
    public void Read_TooManyRows_Rejected_LimitItselfAccepted()
    {
        var limits = SpreadsheetLimits.Default with { MaxDataRows = 3 };
        IReadOnlyList<object?>[] Rows(int n) =>
            [
                ["Unvan"],
                .. Enumerable.Range(1, n).Select(i => (IReadOnlyList<object?>)[$"Müşteri {i}"]),
            ];

        Read(XlsxBuilder.Build(Rows(3)), limits).Rows.Count.ShouldBe(3);
        Read(XlsxBuilder.Build(Rows(4)), limits)
            .Rejection.ShouldBe(SpreadsheetRejection.TooManyRows);
    }

    [Fact]
    public void Template_ReadsBackHeaders()
    {
        var template = new OpenXmlSpreadsheetWriter().Template(
            "Müşteriler",
            ["Unvan", "Yetkili kişi", "E-posta", "Telefon", "Etiketler"]
        );

        var result = Read(template);

        result.Rejection.ShouldBe(SpreadsheetRejection.None);
        result
            .Header!.Cells.Values.Select(c => c.Text)
            .ShouldBe(["Unvan", "Yetkili kişi", "E-posta", "Telefon", "Etiketler"]);
        result.Rows.ShouldBeEmpty();
    }

    // Review 1 H-1: küçük dosyanın bellekte çoğalması — akışla okunur, sınır aşılınca reddedilir; tahsis sınırlı.
    private static (SpreadsheetReadResult Result, long Allocated) Measure(byte[] bytes)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        var result = Read(bytes);
        return (result, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Read_HugeSharedStringTable_RejectedWithBoundedAllocation()
    {
        var bytes = XlsxBuilder.ReplaceEntry(
            XlsxBuilder.Build([
                ["Unvan"],
                ["A"],
            ]),
            "xl/sharedStrings.xml",
            w =>
            {
                w.Write(
                    "<sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">"
                );
                for (var i = 0; i < 400_000; i++)
                {
                    w.Write("<si><t>a</t></si>");
                }

                w.Write("</sst>");
            }
        );

        bytes.Length.ShouldBeLessThan(1024 * 1024);
        var (result, allocated) = Measure(bytes);
        result.Rejection.ShouldBe(SpreadsheetRejection.TooLarge);
        allocated.ShouldBeLessThan(300L * 1024 * 1024);
    }

    [Fact]
    public void Read_RowWithTooManyCellsOrTooManyCellsInTotal_Rejected()
    {
        const string Sheet =
            "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>";
        var wide = XlsxBuilder.ReplaceEntry(
            XlsxBuilder.Build([
                ["Unvan"],
                ["A"],
            ]),
            "xl/worksheets/sheet1.xml",
            w =>
            {
                w.Write(Sheet + "<row r=\"1\">");
                for (var i = 0; i < 500_000; i++)
                {
                    w.Write("<c><v>1</v></c>");
                }

                w.Write("</row></sheetData></worksheet>");
            }
        );
        var (wideResult, allocated) = Measure(wide);
        wideResult.Rejection.ShouldBe(SpreadsheetRejection.TooLarge);
        allocated.ShouldBeLessThan(300L * 1024 * 1024);

        var limits = SpreadsheetLimits.Default with { MaxCells = 50 };
        var many = XlsxBuilder.Build([
            ["Unvan", "B"],
            .. Enumerable.Range(1, 30).Select(i => (IReadOnlyList<object?>)[$"M{i}", 1L]),
        ]);
        Read(many, limits).Rejection.ShouldBe(SpreadsheetRejection.TooLarge);
        Read(many).Rejection.ShouldBe(SpreadsheetRejection.None);
    }

    [Fact]
    public void Read_RowsOrColumnsGoingBackwards_Rejected()
    {
        const string Sheet =
            "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>";
        string[] bodies =
        [
            "<row r=\"2\"><c r=\"A2\" t=\"inlineStr\"><is><t>x</t></is></c></row><row r=\"2\"><c r=\"A2\"><v>1</v></c></row>",
            "<row r=\"5\"><c r=\"A5\"><v>1</v></c></row><row r=\"3\"><c r=\"A3\"><v>1</v></c></row>",
            "<row r=\"9999999999\"><c r=\"A1\"><v>1</v></c></row>",
            "<row r=\"1\"><c r=\"B1\"><v>1</v></c><c r=\"A1\"><v>1</v></c></row>",
            "<row r=\"1\"><c r=\"ZZZZ1\"><v>1</v></c></row>",
        ];
        foreach (var body in bodies)
        {
            var bytes = XlsxBuilder.ReplaceEntry(
                XlsxBuilder.Build([
                    ["Unvan"],
                    ["A"],
                ]),
                "xl/worksheets/sheet1.xml",
                w => w.Write(Sheet + body + "</sheetData></worksheet>")
            );
            Read(bytes).Rejection.ShouldBe(SpreadsheetRejection.NotXlsx, body);
        }
    }

    [Fact]
    public void Read_WhitespaceCellsAndOutOfRangeDates()
    {
        var bytes = XlsxBuilder.Build([
            ["Unvan", "Telefon"],
            ["   ", null],
            ["Gerçek", new XlsxDate(new DateTime(2026, 1, 2))],
        ]);
        var result = Read(bytes);
        result.Rows.Select(r => r.RowNumber).ShouldBe([3]);
        result.Rows[0].Cells["B"].Text.ShouldBe("02.01.2026");

        // Tarih biçimli hücrede aralık dışı sayı: sayı metni (dosya reddedilmez).
        var outOfRange = XlsxBuilder.ReplaceEntry(
            XlsxBuilder.Build([
                ["Unvan", "Telefon"],
                ["A", new XlsxDate(new DateTime(2026, 1, 2))],
            ]),
            "xl/worksheets/sheet1.xml",
            w =>
                w.Write(
                    "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>"
                        + "<row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>Unvan</t></is></c><c r=\"B1\" t=\"inlineStr\"><is><t>Telefon</t></is></c></row>"
                        + "<row r=\"2\"><c r=\"A2\" t=\"inlineStr\"><is><t>A</t></is></c><c r=\"B2\" s=\"1\"><v>5321234567</v></c></row>"
                        + "</sheetData></worksheet>"
                )
        );
        var read = Read(outOfRange);
        read.Rejection.ShouldBe(SpreadsheetRejection.None);
        read.Rows[0].Cells["B"].Text.ShouldBe("5321234567");
    }

    [Fact]
    public void Read_MacroContentTypeAndLyingSizeBomb_Rejected()
    {
        var valid = XlsxBuilder.Build([
            ["Unvan"],
            ["A"],
        ]);
        Read(XlsxBuilder.WithMacroContentType(valid))
            .Rejection.ShouldBe(SpreadsheetRejection.MacroEnabled);

        // Paylaşılan dize tablosu 30 MB açılır ama 1.000 bayt bildirir.
        var bomb = XlsxBuilder.ReplaceEntry(valid, "xl/sharedStrings.xml", w =>
        {
            w.Write(
                "<sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><si><t>"
            );
            w.Write(new string('a', 30 * 1024 * 1024));
            w.Write("</t></si></sst>");
        });
        var lying = XlsxBuilder.WithLyingSize(bomb, "xl/sharedStrings.xml", 1_000);
        var (result, allocated) = Measure(lying);
        result.Rejection.ShouldNotBe(SpreadsheetRejection.None);
        allocated.ShouldBeLessThan(300L * 1024 * 1024);
    }

    // Review 1 M-1: ilk sekme grafik sayfasıysa ilk çalışma sayfası okunur (500 yok).
    [Fact]
    public void Read_ChartsheetFirst_ReadsFirstWorksheet()
    {
        var bytes = XlsxBuilder.WithChartsheetFirst(
            XlsxBuilder.Build([
                ["Unvan"],
                ["Grafikli Kitap"],
            ])
        );

        var result = Read(bytes);

        result.Rejection.ShouldBe(SpreadsheetRejection.None);
        result.Rows.ShouldHaveSingleItem().Cells["A"].Text.ShouldBe("Grafikli Kitap");
    }

    // Review 2 R2-H-1: derin iç içe XML açılmadan reddedilir — bellek ve süre sınırlı.
    [Fact]
    public void Read_DeeplyNestedWorksheet_RejectedWithBoundedAllocation()
    {
        var bytes = XlsxBuilder.ReplaceEntry(
            XlsxBuilder.Build([
                ["Unvan"],
                ["A"],
            ]),
            "xl/worksheets/sheet1.xml",
            w =>
            {
                w.Write(
                    "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData><row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>Unvan</t></is></c></row></sheetData>"
                );
                for (var i = 0; i < 3_000_000; i++)
                {
                    w.Write("<a>");
                }
            }
        );

        bytes.Length.ShouldBeLessThan(200 * 1024);
        var (result, allocated) = Measure(bytes);
        result.Rejection.ShouldBe(SpreadsheetRejection.TooLarge);
        allocated.ShouldBeLessThan(100L * 1024 * 1024);
    }

    [Fact]
    public void Read_DeeplyNestedRelationships_RejectedQuickly()
    {
        var bytes = XlsxBuilder.ReplaceEntry(
            XlsxBuilder.Build([
                ["Unvan"],
                ["A"],
            ]),
            "xl/_rels/workbook.xml.rels",
            w =>
            {
                w.Write(
                    "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                );
                for (var i = 0; i < 160_000; i++)
                {
                    w.Write("<a>");
                }
            }
        );

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var result = Read(bytes);
        watch.Stop();

        result.Rejection.ShouldBe(SpreadsheetRejection.TooLarge);
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(1));
    }

    // Review 3 R3-H-1: şekil denetimi parça adına bakmaz — .dat adlı derin sayfa da reddedilir; .xml olmayan adlı
    // okunan parça (derin olmasa da) okunamaz dosyadır.
    [Fact]
    public void Read_NonXmlNamedParts_DeepRejectedAndShallowUnreadable()
    {
        var renamed = XlsxBuilder.RenamePart(
            XlsxBuilder.Build([
                ["Unvan"],
                ["A"],
            ]),
            "xl/worksheets/sheet1.xml",
            "xl/worksheets/sheet1.dat"
        );
        Read(renamed).Rejection.ShouldBe(SpreadsheetRejection.NotXlsx);

        var deep = XlsxBuilder.ReplaceEntry(renamed, "xl/worksheets/sheet1.dat", w =>
        {
            w.Write(
                "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData/>"
            );
            for (var i = 0; i < 3_000_000; i++)
            {
                w.Write("<a>");
            }
        });
        var (result, allocated) = Measure(deep);
        result.Rejection.ShouldBe(SpreadsheetRejection.TooLarge);
        allocated.ShouldBeLessThan(100L * 1024 * 1024);
    }

    // Review 3 R3-M-1: öğe başına öznitelik sayısı ve öznitelik değeri uzunluğu sınırlı.
    [Fact]
    public void Read_ManyAttributesOrHugeAttributeValue_Rejected()
    {
        const string Root =
            "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>";
        var many = XlsxBuilder.ReplaceEntry(
            XlsxBuilder.Build([
                ["Unvan"],
                ["A"],
            ]),
            "xl/worksheets/sheet1.xml",
            w =>
            {
                w.Write(Root + "<row r=\"1\"><c r=\"A1\"");
                for (var i = 0; i < 500_000; i++)
                {
                    w.Write($" a{i}=\"1\"");
                }

                w.Write("><v>1</v></c></row></sheetData></worksheet>");
            }
        );
        var (manyResult, manyAllocated) = Measure(many);
        manyResult.Rejection.ShouldBe(SpreadsheetRejection.TooLarge);
        manyAllocated.ShouldBeLessThan(400L * 1024 * 1024);

        var huge = XlsxBuilder.ReplaceEntry(
            XlsxBuilder.Build([
                ["Unvan"],
                ["A"],
            ]),
            "xl/worksheets/sheet1.xml",
            w =>
            {
                w.Write(Root + "<row r=\"1\" x=\"");
                w.Write(new string('a', 9_000_000));
                w.Write("\"><c r=\"A1\"><v>1</v></c></row></sheetData></worksheet>");
            }
        );
        var (hugeResult, hugeAllocated) = Measure(huge);
        hugeResult.Rejection.ShouldBe(SpreadsheetRejection.TooLarge);
        hugeAllocated.ShouldBeLessThan(200L * 1024 * 1024);
    }

    // Review 4 R4-H-1: seçim sezgisi yok — baştaki boşluk, BOM'suz UTF-16BE ve parça bölümleri ön taramayı atlatamaz.
    private static byte[] DeepSheet(string prefix, System.Text.Encoding encoding) =>
        XlsxBuilder.ReplaceEntry(
            XlsxBuilder.Build([
                ["Unvan"],
                ["A"],
            ]),
            "xl/worksheets/sheet1.xml",
            w =>
            {
                w.Write(
                    prefix
                        + "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData/>"
                );
                for (var i = 0; i < 1_000_000; i++)
                {
                    w.Write("<a>");
                }
            },
            encoding
        );

    [Fact]
    public void Read_DeepSheetWithLeadingWhitespaceOrUtf16WithoutBom_Rejected()
    {
        var utf8 = new System.Text.UTF8Encoding(false);
        var utf16be = new System.Text.UnicodeEncoding(bigEndian: true, byteOrderMark: false);
        foreach (
            var bytes in new[]
            {
                DeepSheet(" ", utf8),
                DeepSheet("\r\n\t", utf8),
                DeepSheet(string.Empty, utf16be),
            }
        )
        {
            var (result, allocated) = Measure(bytes);
            result.Rejection.ShouldBe(SpreadsheetRejection.TooLarge);
            allocated.ShouldBeLessThan(100L * 1024 * 1024);
        }
    }

    [Fact]
    public void Read_PieceSplitPart_Unreadable()
    {
        var bytes = XlsxBuilder.SplitIntoPieces(
            XlsxBuilder.Build([
                ["Unvan"],
                ["A"],
            ]),
            "xl/worksheets/sheet1.xml"
        );

        var (result, allocated) = Measure(bytes);
        result.Rejection.ShouldBe(SpreadsheetRejection.NotXlsx);
        allocated.ShouldBeLessThan(50L * 1024 * 1024);
    }

    [Fact]
    public void Read_DeepRelationshipsWithLeadingWhitespace_RejectedQuickly()
    {
        var bytes = XlsxBuilder.ReplaceEntry(
            XlsxBuilder.Build([
                ["Unvan"],
                ["A"],
            ]),
            "xl/_rels/workbook.xml.rels",
            w =>
            {
                w.Write(
                    " <Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                );
                for (var i = 0; i < 100_000; i++)
                {
                    w.Write("<a>");
                }
            }
        );

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var result = Read(bytes);
        watch.Stop();

        result.Rejection.ShouldBe(SpreadsheetRejection.TooLarge);
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(1));
    }

    // Spec 0022: hücre türü — tutar ve tarih için sayı/tarih hücresi metinden ayrılır.
    [Fact]
    public void Read_CellKinds()
    {
        var bytes = XlsxBuilder.Build([
            ["Unvan", "Tutar", "Tarih", "Bayrak"],
            ["1.250", 1.25, new XlsxDate(new DateTime(2026, 3, 5)), true],
        ]);

        var row = Read(bytes).Rows.Single();

        row.Cells["A"].ShouldBe(new SpreadsheetCell("1.250", false, SpreadsheetCellKind.Text));
        row.Cells["B"].ShouldBe(new SpreadsheetCell("1.25", false, SpreadsheetCellKind.Number));
        row.Cells["C"].ShouldBe(new SpreadsheetCell("05.03.2026", false, SpreadsheetCellKind.Date));
        row.Cells["D"].ShouldBe(new SpreadsheetCell("DOĞRU", false, SpreadsheetCellKind.Boolean));
    }

    // Spec 0022 review 1 M-1, I-3: özel biçimli tarih hücresi Date; OLE alt sınırı dışlayıcı (dosya reddedilmez).
    [Fact]
    public void Read_CustomDateFormatAndOleLowerBound()
    {
        var bytes = XlsxBuilder.Build([
            ["Unvan", "Tarih"],
            ["A", new XlsxCustomDate(new DateTime(2026, 3, 5))],
        ]);
        Read(bytes)
            .Rows.Single()
            .Cells["B"]
            .ShouldBe(new SpreadsheetCell("05.03.2026", false, SpreadsheetCellKind.Date));

        var lower = XlsxBuilder.ReplaceEntry(bytes, "xl/worksheets/sheet1.xml", w =>
            w.Write(
                "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>"
                    + "<row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>Unvan</t></is></c></row>"
                    + "<row r=\"2\"><c r=\"A2\" s=\"2\"><v>-657435</v></c></row>"
                    + "</sheetData></worksheet>"
            )
        );
        var read = Read(lower);
        read.Rejection.ShouldBe(SpreadsheetRejection.None);
        read.Rows.Single()
            .Cells["A"]
            .ShouldBe(new SpreadsheetCell("-657435", false, SpreadsheetCellKind.Number));
    }
}
