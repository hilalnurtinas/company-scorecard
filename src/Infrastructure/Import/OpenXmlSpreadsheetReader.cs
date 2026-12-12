using System.Globalization;
using System.IO.Compression;
using System.Xml;
using CompanyScorecard.Application.Common.Import;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace CompanyScorecard.Infrastructure.Import;

/// <summary>
/// Güvenilmeyen <c>.xlsx</c> okuyucu (spec 0021 Req 3–6, hassas alan 5; plan R1). Önce zip kabuğu denetlenir
/// (giriş sayısı, bildirilen açılmış boyut, makro, içerik türü); sonra yalnız ilk sayfa akışla
/// (<see cref="OpenXmlReader"/>) okunur. Formül değerlendirilmez, önbellekteki sonucu da kullanılmaz. Hiçbir
/// hücre içeriği loglanmaz (KVKK).
/// </summary>
public sealed class OpenXmlSpreadsheetReader : ISpreadsheetReader
{
    private const string WorkbookContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";
    private const long MaxContentTypesBytes = 1024 * 1024;
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public SpreadsheetReadResult Read(Stream file, SpreadsheetLimits limits)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(limits);
        using var buffer = new MemoryStream();
        file.CopyTo(buffer);
        try
        {
            buffer.Position = 0;
            var shell = InspectShell(buffer, limits);
            if (shell != SpreadsheetRejection.None)
            {
                return SpreadsheetReadResult.Rejected(shell);
            }

            buffer.Position = 0;
            return ReadFirstSheet(buffer, limits);
        }
        catch (Exception e) when (IsUnreadable(e))
        {
            return SpreadsheetReadResult.Rejected(SpreadsheetRejection.NotXlsx);
        }
    }

    private static bool IsUnreadable(Exception e) =>
        e
            is InvalidDataException
                or OpenXmlPackageException
                or XmlException
                or FileFormatException
                or InvalidOperationException
                or ArgumentException
                or FormatException
                or OverflowException
                or IOException
                or KeyNotFoundException;

    /// <summary>Zip kabuğu: bomba sınırları, makro, çalışma kitabı içerik türü. Zip olmayan dosya (şifreli CFB, CSV) okunamaz.</summary>
    private static SpreadsheetRejection InspectShell(Stream buffer, SpreadsheetLimits limits)
    {
        using var zip = new ZipArchive(buffer, ZipArchiveMode.Read, leaveOpen: true);
        if (zip.Entries.Count > limits.MaxEntries)
        {
            return SpreadsheetRejection.TooLarge;
        }

        long declared = 0;
        foreach (var entry in zip.Entries)
        {
            declared += entry.Length;
            if (declared > limits.MaxUncompressedBytes)
            {
                return SpreadsheetRejection.TooLarge;
            }

            if (entry.FullName.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase))
            {
                return SpreadsheetRejection.MacroEnabled;
            }
        }

        var types = zip.GetEntry("[Content_Types].xml");
        if (types is null || types.Length > MaxContentTypesBytes)
        {
            return SpreadsheetRejection.NotXlsx;
        }

        string content;
        using (var reader = new StreamReader(types.Open()))
        {
            content = reader.ReadToEnd();
        }

        if (content.Contains("macroEnabled", StringComparison.OrdinalIgnoreCase))
        {
            return SpreadsheetRejection.MacroEnabled;
        }

        return content.Contains(WorkbookContentType, StringComparison.Ordinal)
            ? SpreadsheetRejection.None
            : SpreadsheetRejection.NotXlsx;
    }

    private static SpreadsheetReadResult ReadFirstSheet(Stream buffer, SpreadsheetLimits limits)
    {
        var settings = new OpenSettings
        {
            AutoSave = false,
            MaxCharactersInPart = limits.MaxUncompressedBytes,
        };
        using var document = SpreadsheetDocument.Open(buffer, false, settings);
        if (document.DocumentType != SpreadsheetDocumentType.Workbook)
        {
            return SpreadsheetReadResult.Rejected(SpreadsheetRejection.MacroEnabled);
        }

        var workbook = document.WorkbookPart;
        var sheet = workbook?.Workbook?.Sheets?.Elements<Sheet>().FirstOrDefault();
        if (workbook is null || sheet?.Id?.Value is not { } sheetId)
        {
            return SpreadsheetReadResult.Rejected(SpreadsheetRejection.NotXlsx);
        }

        var worksheet = (WorksheetPart)workbook.GetPartById(sheetId);
        var shared = SharedStrings(workbook);
        var formats = CellFormats(workbook);

        SpreadsheetRow? header = null;
        List<SpreadsheetRow> rows = [];
        var position = 0;
        using var reader = OpenXmlReader.Create(worksheet);
        while (reader.Read())
        {
            if (reader.ElementType != typeof(Row) || !reader.IsStartElement)
            {
                continue;
            }

            var row = (Row)reader.LoadCurrentElement()!;
            position = row.RowIndex?.Value is { } index ? (int)index : position + 1;
            var cells = Cells(row, shared, formats);
            if (cells.Count == 0)
            {
                continue;
            }

            var read = new SpreadsheetRow(position, cells);
            if (header is null)
            {
                header = read;
                continue;
            }

            if (rows.Count == limits.MaxDataRows)
            {
                return SpreadsheetReadResult.Rejected(SpreadsheetRejection.TooManyRows);
            }

            rows.Add(read);
        }

        return new SpreadsheetReadResult(SpreadsheetRejection.None, header, rows);
    }

    private static List<string> SharedStrings(WorkbookPart workbook)
    {
        var table = workbook.SharedStringTablePart?.SharedStringTable;
        if (table is null)
        {
            return [];
        }

        // Fonetik (rPh) metin görüntülenmez; yalnız t ögeleri.
        return
        [
            .. table
                .Elements<SharedStringItem>()
                .Select(item =>
                    string.Concat(
                        item.Descendants<Text>()
                            .Where(t => t.Ancestors<PhoneticRun>().FirstOrDefault() is null)
                            .Select(t => t.Text)
                    )
                ),
        ];
    }

    private static List<uint> CellFormats(WorkbookPart workbook)
    {
        var formats = workbook.WorkbookStylesPart?.Stylesheet?.CellFormats;
        return formats is null
            ? []
            : [.. formats.Elements<CellFormat>().Select(f => f.NumberFormatId?.Value ?? 0)];
    }

    private static Dictionary<string, SpreadsheetCell> Cells(
        Row row,
        List<string> shared,
        List<uint> formats
    )
    {
        var cells = new Dictionary<string, SpreadsheetCell>(StringComparer.Ordinal);
        var column = 0;
        foreach (var cell in row.Elements<Cell>())
        {
            var letters = cell.CellReference?.Value is { } reference
                ? new string([.. reference.TakeWhile(char.IsAsciiLetter)]).ToUpperInvariant()
                : ColumnName(column + 1);
            column = ColumnIndex(letters);
            if (cell.CellFormula is not null)
            {
                cells[letters] = new SpreadsheetCell(string.Empty, true);
                continue;
            }

            var text = Text(cell, shared, formats);
            if (text.Length > 0)
            {
                cells[letters] = new SpreadsheetCell(text, false);
            }
        }

        return cells;
    }

    private static string Text(Cell cell, List<string> shared, List<uint> formats)
    {
        var raw = cell.CellValue?.Text ?? string.Empty;
        var type = cell.DataType?.Value;
        if (type == CellValues.SharedString)
        {
            var index = int.Parse(raw, NumberStyles.None, Invariant);
            return shared[index];
        }

        if (type == CellValues.InlineString)
        {
            return string.Concat(cell.InlineString?.Descendants<Text>().Select(t => t.Text) ?? []);
        }

        if (type == CellValues.Boolean)
        {
            return raw == "1" ? "DOĞRU" : "YANLIŞ";
        }

        if (type == CellValues.Date)
        {
            return DateTime
                .Parse(raw, Invariant, DateTimeStyles.RoundtripKind)
                .ToString("dd.MM.yyyy", Invariant);
        }

        if (type == CellValues.String || type == CellValues.Error)
        {
            return raw;
        }

        if (raw.Length == 0)
        {
            return string.Empty;
        }

        var style = (int?)cell.StyleIndex?.Value ?? 0;
        var format = style < formats.Count ? formats[style] : 0;
        var number = double.Parse(raw, NumberStyles.Float, Invariant);
        if (format is >= 14 and <= 17 or 22)
        {
            return DateTime.FromOADate(number).ToString("dd.MM.yyyy", Invariant);
        }

        return decimal.TryParse(raw, NumberStyles.Float, Invariant, out var value)
            ? value.ToString(Invariant)
            : raw;
    }

    private static int ColumnIndex(string letters) =>
        letters.Aggregate(0, (acc, c) => (acc * 26) + (c - 'A' + 1));

    private static string ColumnName(int index)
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
