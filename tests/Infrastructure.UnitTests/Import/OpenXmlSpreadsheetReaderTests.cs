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
}
