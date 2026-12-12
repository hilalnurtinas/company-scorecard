using System.Globalization;
using System.IO.Compression;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace CompanyScorecard.TestSupport.Import;

/// <summary>Formül hücresi: <c>=</c> olmadan formül metni ve önbellekteki sonuç.</summary>
public sealed record XlsxFormula(string Formula, string CachedValue);

/// <summary>Satır içi dize hücresi (paylaşılan dize tablosu yerine).</summary>
public sealed record XlsxInline(string Text);

/// <summary>Tarih biçimli (numFmtId 14) sayı hücresi.</summary>
public sealed record XlsxDate(DateTime Value);

/// <summary>Özel tarih biçimli (numFmtId 164, <c>d mmmm yyyy</c>) sayı hücresi (spec 0022 review 1 M-1).</summary>
public sealed record XlsxCustomDate(DateTime Value);

/// <summary>Ham <c>&lt;v&gt;</c> metniyle sayı hücresi (ör. Excel'in 17 basamaklı yazımı; spec 0022 review 1 H-1).</summary>
public sealed record XlsxRawNumber(string Raw);

/// <summary>
/// Testlerde <c>.xlsx</c> üretir (spec 0021): repoya ikili dosya eklenmez. Hücre: <c>string</c> (paylaşılan
/// dize), <see cref="XlsxInline"/>, <c>double</c>/<c>long</c> (sayı), <c>bool</c>, <see cref="XlsxDate"/>,
/// <see cref="XlsxFormula"/>, <c>null</c> (boş). Satır numarası listedeki sıradır (1'den).
/// </summary>
public static class XlsxBuilder
{
    public static byte[] Build(
        IEnumerable<IReadOnlyList<object?>> rows,
        string sheetName = "Sayfa1"
    )
    {
        using var stream = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbook = document.AddWorkbookPart();
            workbook.Workbook = new Workbook();
            var styles = workbook.AddNewPart<WorkbookStylesPart>();
            styles.Stylesheet = new Stylesheet(
                new NumberingFormats(
                    new NumberingFormat { NumberFormatId = 164, FormatCode = "d mmmm yyyy" }
                ),
                new Fonts(new Font()),
                new Fills(new Fill(new PatternFill { PatternType = PatternValues.None })),
                new Borders(new Border()),
                new CellFormats(
                    new CellFormat { NumberFormatId = 0 },
                    new CellFormat { NumberFormatId = 14, ApplyNumberFormat = true },
                    new CellFormat { NumberFormatId = 164, ApplyNumberFormat = true }
                )
            );
            var sharedPart = workbook.AddNewPart<SharedStringTablePart>();
            var shared = new SharedStringTable();
            var sharedIndex = new Dictionary<string, int>(StringComparer.Ordinal);
            var sheetData = new SheetData();
            var r = 0;
            foreach (var cells in rows)
            {
                r++;
                var row = new Row { RowIndex = (uint)r };
                for (var c = 0; c < cells.Count; c++)
                {
                    var cell = ToCell(cells[c], shared, sharedIndex);
                    if (cell is null)
                    {
                        continue;
                    }

                    cell.CellReference = $"{Column(c + 1)}{r}";
                    row.Append(cell);
                }

                sheetData.Append(row);
            }

            sharedPart.SharedStringTable = shared;
            var worksheet = workbook.AddNewPart<WorksheetPart>();
            worksheet.Worksheet = new Worksheet(sheetData);
            workbook.Workbook.AppendChild(
                new Sheets(
                    new Sheet
                    {
                        Id = workbook.GetIdOfPart(worksheet),
                        SheetId = 1,
                        Name = sheetName,
                    }
                )
            );
        }

        return stream.ToArray();
    }

    /// <summary>Geçerli bir dosyaya makro projesi ekler ve içerik türünü makrolu yapar (uzantı yine .xlsx).</summary>
    public static byte[] WithMacro(byte[] xlsx)
    {
        using var stream = new MemoryStream();
        stream.Write(xlsx);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.CreateEntry("xl/vbaProject.bin");
            using var writer = entry.Open();
            writer.Write([0xD0, 0xCF, 0x11, 0xE0]);
        }

        return stream.ToArray();
    }

    /// <summary>Küçük sıkıştırılmış, çok büyük açılan bir girdi ekler (sıkıştırma bombası).</summary>
    public static byte[] WithBomb(byte[] xlsx, long uncompressedBytes)
    {
        using var stream = new MemoryStream();
        stream.Write(xlsx);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.CreateEntry("xl/media/zeros.bin", CompressionLevel.SmallestSize);
            using var writer = entry.Open();
            var block = new byte[1024 * 1024];
            for (long written = 0; written < uncompressedBytes; written += block.Length)
            {
                writer.Write(block);
            }
        }

        return stream.ToArray();
    }

    /// <summary>İlk sekmesi grafik sayfası olan çalışma kitabı (ChartsheetPart önce, sonra veri sayfası).</summary>
    public static byte[] WithChartsheetFirst(byte[] xlsx)
    {
        using var stream = new MemoryStream();
        stream.Write(xlsx);
        using (var document = SpreadsheetDocument.Open(stream, true))
        {
            var workbook = document.WorkbookPart!;
            var chart = workbook.AddNewPart<ChartsheetPart>();
            chart.Chartsheet = new Chartsheet(
                new ChartSheetViews(new ChartSheetView { WorkbookViewId = 0 })
            );
            var sheets = workbook.Workbook!.Sheets!;
            sheets.InsertAt(
                new Sheet
                {
                    Id = workbook.GetIdOfPart(chart),
                    SheetId = 2,
                    Name = "Grafik",
                },
                0
            );
            workbook.Workbook!.Save();
        }

        return stream.ToArray();
    }

    /// <summary>
    /// Bir parçayı başka adla taşır (içerik türü ve ilişki hedefi de güncellenir): SDK parçayı uzantısına değil
    /// içerik türüne göre açar (review 3 R3-H-1).
    /// </summary>
    public static byte[] RenamePart(byte[] xlsx, string path, string newPath)
    {
        using var stream = new MemoryStream();
        stream.Write(xlsx);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            var fileName = Path.GetFileName(path);
            var newFileName = Path.GetFileName(newPath);
            foreach (var name in new[] { "[Content_Types].xml", "xl/_rels/workbook.xml.rels" })
            {
                var entry = zip.GetEntry(name)!;
                string content;
                using (var reader = new StreamReader(entry.Open()))
                {
                    content = reader.ReadToEnd();
                }

                entry.Delete();
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(content.Replace(fileName, newFileName, StringComparison.Ordinal));
            }

            var old = zip.GetEntry(path)!;
            byte[] body;
            using (var source = old.Open())
            using (var copy = new MemoryStream())
            {
                source.CopyTo(copy);
                body = copy.ToArray();
            }

            old.Delete();
            using var target = zip.CreateEntry(newPath).Open();
            target.Write(body);
        }

        return stream.ToArray();
    }

    /// <summary>Bir parçayı iki OPC bölümüne ayırır (<c>[0].piece</c>, <c>[1].last.piece</c>; review 4 R4-H-1).</summary>
    public static byte[] SplitIntoPieces(byte[] xlsx, string path)
    {
        using var stream = new MemoryStream();
        stream.Write(xlsx);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            var old = zip.GetEntry(path)!;
            byte[] body;
            using (var source = old.Open())
            using (var copy = new MemoryStream())
            {
                source.CopyTo(copy);
                body = copy.ToArray();
            }

            old.Delete();
            var half = body.Length / 2;
            using (var first = zip.CreateEntry($"{path}/[0].piece").Open())
            {
                first.Write(body, 0, half);
            }

            using var last = zip.CreateEntry($"{path}/[1].last.piece").Open();
            last.Write(body, half, body.Length - half);
        }

        return stream.ToArray();
    }

    /// <summary>Bir zip girişinin içeriğini akışla yeniden yazar (kötü niyetli parça şekilleri için).</summary>
    public static byte[] ReplaceEntry(
        byte[] xlsx,
        string path,
        Action<StreamWriter> write,
        System.Text.Encoding? encoding = null
    )
    {
        using var stream = new MemoryStream();
        stream.Write(xlsx);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.GetEntry(path)?.Delete();
            var entry = zip.CreateEntry(path, CompressionLevel.SmallestSize);
            using var writer = new StreamWriter(
                entry.Open(),
                encoding ?? new System.Text.UTF8Encoding(false)
            );
            write(writer);
        }

        return stream.ToArray();
    }

    /// <summary>
    /// Çalışma kitabının içerik türünü makrolu yapar (vbaProject.bin eklemeden): içerik türüyle makro tespiti.
    /// </summary>
    public static byte[] WithMacroContentType(byte[] xlsx)
    {
        using var stream = new MemoryStream();
        stream.Write(xlsx);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.GetEntry("[Content_Types].xml")!;
            string content;
            using (var reader = new StreamReader(entry.Open()))
            {
                content = reader.ReadToEnd();
            }

            entry.Delete();
            var replaced = zip.CreateEntry("[Content_Types].xml");
            using var writer = new StreamWriter(replaced.Open());
            writer.Write(
                content.Replace(
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml",
                    "application/vnd.ms-excel.sheet.macroEnabled.main+xml",
                    StringComparison.Ordinal
                )
            );
        }

        return stream.ToArray();
    }

    /// <summary>
    /// Bir girişin bildirdiği açılmış boyutu küçültür (yalan söyleyen bomba): yerel başlık ve merkez dizin
    /// kayıtlarındaki "uncompressed size" alanı <paramref name="declared"/> yapılır.
    /// </summary>
    public static byte[] WithLyingSize(byte[] xlsx, string path, uint declared)
    {
        var bytes = (byte[])xlsx.Clone();
        var name = System.Text.Encoding.UTF8.GetBytes(path);
        for (var i = 0; i + 46 < bytes.Length; i++)
        {
            var signature = BitConverter.ToUInt32(bytes, i);
            if (
                signature == 0x04034b50
                && Matches(bytes, i + 30, name, BitConverter.ToUInt16(bytes, i + 26))
            )
            {
                BitConverter.GetBytes(declared).CopyTo(bytes, i + 22);
            }
            else if (
                signature == 0x02014b50
                && Matches(bytes, i + 46, name, BitConverter.ToUInt16(bytes, i + 28))
            )
            {
                BitConverter.GetBytes(declared).CopyTo(bytes, i + 24);
            }
        }

        return bytes;
    }

    private static bool Matches(byte[] bytes, int offset, byte[] name, int length) =>
        length == name.Length
        && offset + length <= bytes.Length
        && bytes.AsSpan(offset, length).SequenceEqual(name);

    private static Cell? ToCell(
        object? value,
        SharedStringTable shared,
        Dictionary<string, int> sharedIndex
    ) =>
        value switch
        {
            null => null,
            string s => new Cell
            {
                DataType = CellValues.SharedString,
                CellValue = new CellValue(
                    Shared(s, shared, sharedIndex).ToString(CultureInfo.InvariantCulture)
                ),
            },
            XlsxInline i => new Cell
            {
                DataType = CellValues.InlineString,
                InlineString = new InlineString(new Text(i.Text)),
            },
            bool b => new Cell
            {
                DataType = CellValues.Boolean,
                CellValue = new CellValue(b ? "1" : "0"),
            },
            XlsxDate d => new Cell
            {
                StyleIndex = 1,
                CellValue = new CellValue(
                    d.Value.ToOADate().ToString(CultureInfo.InvariantCulture)
                ),
            },
            XlsxCustomDate d => new Cell
            {
                StyleIndex = 2,
                CellValue = new CellValue(
                    d.Value.ToOADate().ToString(CultureInfo.InvariantCulture)
                ),
            },
            XlsxRawNumber r => new Cell { CellValue = new CellValue(r.Raw) },
            XlsxFormula f => new Cell
            {
                DataType = CellValues.String,
                CellFormula = new CellFormula(f.Formula),
                CellValue = new CellValue(f.CachedValue),
            },
            double n => new Cell
            {
                CellValue = new CellValue(n.ToString("R", CultureInfo.InvariantCulture)),
            },
            long n => new Cell
            {
                CellValue = new CellValue(n.ToString(CultureInfo.InvariantCulture)),
            },
            int n => new Cell
            {
                CellValue = new CellValue(n.ToString(CultureInfo.InvariantCulture)),
            },
            _ => throw new ArgumentException($"Desteklenmeyen hücre: {value.GetType().Name}"),
        };

    private static int Shared(string text, SharedStringTable shared, Dictionary<string, int> index)
    {
        if (!index.TryGetValue(text, out var i))
        {
            i = index.Count;
            index[text] = i;
            shared.Append(
                new SharedStringItem(new Text(text) { Space = SpaceProcessingModeValues.Preserve })
            );
        }

        return i;
    }

    private static string Column(int index)
    {
        var name = string.Empty;
        while (index > 0)
        {
            var rem = (index - 1) % 26;
            name = (char)('A' + rem) + name;
            index = (index - 1) / 26;
        }

        return name;
    }
}
