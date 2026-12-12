using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using CompanyScorecard.Application.Common.Import;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CompanyScorecard.Infrastructure.Import;

/// <summary>
/// Güvenilmeyen <c>.xlsx</c> okuyucu (spec 0021 Req 3–6, hassas alan 5; plan R1, review 1 H-1). Önce zip kabuğu
/// denetlenir (giriş sayısı, bildirilen açılmış boyut, makro, içerik türü); sonra çalışma kitabı, paylaşılan
/// dizeler, hücre biçimleri ve ilk çalışma sayfası <b>akışla</b> (<see cref="OpenXmlReader"/>) okunur — hiçbir
/// parça DOM olarak yüklenmez; dize, hücre ve biçim sayıları sınırlıdır. Formül değerlendirilmez, önbellekteki
/// sonucu da kullanılmaz. Hücre içeriği ve dosya adı loglanmaz (KVKK); okunamayan dosyada yalnız istisna türü.
/// </summary>
public sealed class OpenXmlSpreadsheetReader : ISpreadsheetReader
{
    private const string WorkbookContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";
    private const string RelationshipsNamespace =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const long MaxContentTypesBytes = 1024 * 1024;
    private const int MaxRowNumber = 1_048_576;
    private const int MaxColumnNumber = 16_384;

    /// <summary>Excel özel sayı biçimi kodu sınırı (255 karakter).</summary>
    private const int MaxFormatCodeLength = 255;
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private readonly ILogger<OpenXmlSpreadsheetReader> logger;

    public OpenXmlSpreadsheetReader()
        : this(NullLogger<OpenXmlSpreadsheetReader>.Instance) { }

    public OpenXmlSpreadsheetReader(ILogger<OpenXmlSpreadsheetReader> logger)
    {
        this.logger = logger;
    }

    public SpreadsheetReadResult Read(Stream file, SpreadsheetLimits limits)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(limits);
        var buffer = file;
        MemoryStream? copy = null;
        if (!file.CanSeek)
        {
            copy = new MemoryStream();
            file.CopyTo(copy);
            buffer = copy;
        }

        try
        {
            buffer.Position = 0;
            var shell = InspectShell(buffer, limits);
            if (shell != SpreadsheetRejection.None)
            {
                return SpreadsheetReadResult.Rejected(shell);
            }

            buffer.Position = 0;
            return ReadWorkbook(buffer, limits);
        }
        catch (Exception e) when (IsUnreadable(e))
        {
            // İçerik yok: yalnız istisna türü (review 1 I-1).
            logger.LogWarning("Excel dosyası okunamadı: {ExceptionType}", e.GetType().Name);
            return SpreadsheetReadResult.Rejected(SpreadsheetRejection.NotXlsx);
        }
        finally
        {
            copy?.Dispose();
        }
    }

    private static bool IsUnreadable(Exception e) =>
        e
            is InvalidDataException
                or OpenXmlPackageException
                or XmlException
                or FileFormatException
                or InvalidOperationException
                or InvalidCastException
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

            // OPC parça bölümleri (`[n].piece`) SDK'da tek akışa birleşir; zip girişi = ayrıştırılan akış eşitliği için
            // reddedilir (Excel ve LibreOffice bölümlü parça yazmaz; review 4 R4-H-1).
            if (entry.FullName.EndsWith(".piece", StringComparison.OrdinalIgnoreCase))
            {
                return SpreadsheetRejection.NotXlsx;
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

        if (!content.Contains(WorkbookContentType, StringComparison.Ordinal))
        {
            return SpreadsheetRejection.NotXlsx;
        }

        // XML şekil denetimi açmadan önce, **her girişte koşulsuz** (plan A-5, R-06): seçim sezgisi (ad, ilk bayt) yok —
        // XML başta boşluk, BOM'suz UTF-16/32 ile başlayabilir; SDK parçayı uzantısına değil içerik türüne göre
        // ayrıştırır. Derinlik, öğe başına öznitelik sayısı ve öznitelik değeri uzunluğu sınırlıdır. XML olmayan giriş
        // (resim, ikili) ilk boşluk dışı baytta XmlException verir ve atlanır; aynı ayrıştırıcı aynı baytlarda durur.
        foreach (var entry in zip.Entries)
        {
            if (ExceedsXmlShape(entry, limits))
            {
                return SpreadsheetRejection.TooLarge;
            }
        }

        return SpreadsheetRejection.None;
    }

    private static bool ExceedsXmlShape(ZipArchiveEntry entry, SpreadsheetLimits limits)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = limits.MaxUncompressedBytes,
            IgnoreComments = true,
            IgnoreWhitespace = true,
        };
        try
        {
            using var stream = entry.Open();
            using var reader = XmlReader.Create(stream, settings);
            while (reader.Read())
            {
                if (reader.Depth > limits.MaxXmlDepth)
                {
                    return true;
                }

                if (reader.NodeType != XmlNodeType.Element || !reader.HasAttributes)
                {
                    continue;
                }

                if (reader.AttributeCount > limits.MaxXmlAttributes)
                {
                    return true;
                }

                while (reader.MoveToNextAttribute())
                {
                    if (reader.Value.Length > limits.MaxXmlAttributeChars)
                    {
                        return true;
                    }
                }
            }
        }
        catch (XmlException)
        {
            // İyi biçimli olmayan yan parça burada reddedilmez; okuyucunun açtığı parçaysa SDK reddeder (NotXlsx).
        }

        return false;
    }

    private static SpreadsheetReadResult ReadWorkbook(Stream buffer, SpreadsheetLimits limits)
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
        if (workbook is null)
        {
            return SpreadsheetReadResult.Rejected(SpreadsheetRejection.NotXlsx);
        }

        // İlk çalışma sayfası: grafik sayfası (ChartsheetPart) atlanır (review 1 M-1).
        WorksheetPart? worksheet = null;
        foreach (var id in SheetRelationshipIds(workbook))
        {
            if (workbook.TryGetPartById(id, out var part) && part is WorksheetPart sheetPart)
            {
                worksheet = sheetPart;
                break;
            }
        }

        if (worksheet is null)
        {
            return SpreadsheetReadResult.Rejected(SpreadsheetRejection.NotXlsx);
        }

        // Okunan parçaların adı .xml ile bitmeli (Excel ve LibreOffice hep böyle yazar; review 3 R3-H-1, ek savunma).
        if (
            !IsXmlPart(workbook)
            || !IsXmlPart(worksheet)
            || (workbook.SharedStringTablePart is { } sst && !IsXmlPart(sst))
            || (workbook.WorkbookStylesPart is { } styles && !IsXmlPart(styles))
        )
        {
            return SpreadsheetReadResult.Rejected(SpreadsheetRejection.NotXlsx);
        }

        var shared = SharedStrings(workbook, limits);
        if (shared is null)
        {
            return SpreadsheetReadResult.Rejected(SpreadsheetRejection.TooLarge);
        }

        var formats = CellFormats(workbook, limits);
        if (formats is null)
        {
            return SpreadsheetReadResult.Rejected(SpreadsheetRejection.TooLarge);
        }

        return new SheetReader(shared, formats, limits).Read(worksheet);
    }

    private static bool IsXmlPart(OpenXmlPart part) =>
        part.Uri.OriginalString.EndsWith(".xml", StringComparison.OrdinalIgnoreCase);

    /// <summary>Çalışma kitabındaki sayfaların ilişki kimlikleri, sekme sırasıyla (akışla).</summary>
    private static List<string> SheetRelationshipIds(WorkbookPart workbook)
    {
        List<string> ids = [];
        using var reader = OpenXmlReader.Create(workbook);
        while (reader.Read())
        {
            if (reader.ElementType != typeof(Sheet) || !reader.IsStartElement)
            {
                continue;
            }

            foreach (var attribute in reader.Attributes)
            {
                if (attribute.LocalName == "id" && attribute.NamespaceUri == RelationshipsNamespace)
                {
                    ids.Add(attribute.Value ?? string.Empty);
                }
            }
        }

        return ids;
    }

    /// <summary>Paylaşılan dizeler akışla; fonetik (rPh) metin atlanır. Sınır aşılırsa <c>null</c>.</summary>
    private static List<string>? SharedStrings(WorkbookPart workbook, SpreadsheetLimits limits)
    {
        var part = workbook.SharedStringTablePart;
        if (part is null)
        {
            return [];
        }

        List<string> strings = [];
        long characters = 0;
        StringBuilder? current = null;
        using var reader = OpenXmlReader.Create(part);
        var more = reader.Read();
        while (more)
        {
            if (reader.ElementType == typeof(PhoneticRun) && reader.IsStartElement)
            {
                reader.Skip();
                more = !reader.EOF;
                continue;
            }

            if (reader.ElementType == typeof(SharedStringItem))
            {
                if (current is not null)
                {
                    strings.Add(current.ToString());
                    current = null;
                }

                if (reader.IsStartElement)
                {
                    if (strings.Count >= limits.MaxSharedStrings)
                    {
                        return null;
                    }

                    current = new StringBuilder();
                }
            }
            else if (
                reader.ElementType == typeof(Text)
                && reader.IsStartElement
                && current is not null
            )
            {
                var text = reader.GetText();
                characters += text.Length;
                if (characters > limits.MaxSharedStringChars)
                {
                    return null;
                }

                current.Append(text);
            }

            more = reader.Read();
        }

        if (current is not null)
        {
            strings.Add(current.ToString());
        }

        return strings;
    }

    /// <summary>
    /// Hücre biçimlerinin (cellXfs) tarih biçimi olup olmadığı, akışla (spec 0022 review 1 M-1). Yerleşik tarih biçimleri
    /// (14–17, 22) ve özel biçimlerden (<c>numFmts</c>, kimlik ≥ 164) tarih kodu taşıyanlar tarihtir. Özel biçim sayısı
    /// ve kod uzunluğu sınırlıdır. Sınır aşılırsa <c>null</c>.
    /// </summary>
    private static List<bool>? CellFormats(WorkbookPart workbook, SpreadsheetLimits limits)
    {
        var part = workbook.WorkbookStylesPart;
        if (part is null)
        {
            return [];
        }

        var customDates = new HashSet<uint>();
        var customCount = 0;
        List<bool> formats = [];
        var inCellFormats = false;
        using var reader = OpenXmlReader.Create(part);
        while (reader.Read())
        {
            if (reader.ElementType == typeof(NumberingFormat) && reader.IsStartElement)
            {
                if (++customCount > limits.MaxCellFormats)
                {
                    return null;
                }

                uint id = 0;
                string? code = null;
                foreach (var attribute in reader.Attributes)
                {
                    if (attribute.LocalName == "numFmtId")
                    {
                        id = uint.Parse(attribute.Value ?? "0", NumberStyles.None, Invariant);
                    }
                    else if (attribute.LocalName == "formatCode")
                    {
                        code = attribute.Value;
                    }
                }

                if (code is { Length: <= MaxFormatCodeLength } && IsDateFormatCode(code))
                {
                    customDates.Add(id);
                }

                continue;
            }

            if (reader.ElementType == typeof(CellFormats))
            {
                inCellFormats = reader.IsStartElement;
                continue;
            }

            if (
                !inCellFormats
                || reader.ElementType != typeof(CellFormat)
                || !reader.IsStartElement
            )
            {
                continue;
            }

            if (formats.Count >= limits.MaxCellFormats)
            {
                return null;
            }

            uint format = 0;
            foreach (var attribute in reader.Attributes)
            {
                if (attribute.LocalName == "numFmtId")
                {
                    format = uint.Parse(attribute.Value ?? "0", NumberStyles.None, Invariant);
                }
            }

            formats.Add(format is >= 14 and <= 17 or 22 || customDates.Contains(format));
        }

        return formats;
    }

    /// <summary>
    /// Özel sayı biçimi tarih mi: tırnak içi metin, köşeli parantez (renk, koşul, süre), kaçışlı karakter ve dolgu
    /// çıkarıldıktan sonra gün (<c>d</c>) ya da yıl (<c>y</c>) kodu içeriyorsa. Süre biçimleri (<c>[h]:mm</c>) ve sayı
    /// biçimleri tarih değildir.
    /// </summary>
    internal static bool IsDateFormatCode(string code)
    {
        var plain = new StringBuilder(code.Length);
        for (var i = 0; i < code.Length; i++)
        {
            var c = code[i];
            switch (c)
            {
                case '"':
                    var close = code.IndexOf('"', i + 1);
                    i = close < 0 ? code.Length : close;
                    break;
                case '[':
                    var end = code.IndexOf(']', i + 1);
                    i = end < 0 ? code.Length : end;
                    break;
                case '\\' or '_' or '*':
                    i++;
                    break;
                default:
                    plain.Append(char.ToLowerInvariant(c));
                    break;
            }
        }

        var text = plain.ToString();
        return text.Contains('d') || text.Contains('y');
    }

    /// <summary>Çalışma sayfasının akış okuyucusu: satırları ve dolu hücreleri sınırlar içinde toplar.</summary>
    private sealed class SheetReader(
        List<string> shared,
        List<bool> dateFormats,
        SpreadsheetLimits limits
    )
    {
        private SpreadsheetRow? header;
        private readonly List<SpreadsheetRow> rows = [];
        private Dictionary<string, SpreadsheetCell>? rowCells;
        private int rowNumber;
        private int previousColumn;
        private int totalCells;

        private bool cellOpen;
        private string cellColumn = string.Empty;
        private string? cellType;
        private int cellStyle;
        private bool cellFormula;
        private string? cellValue;
        private StringBuilder? cellInline;

        private SpreadsheetRejection rejection;

        public SpreadsheetReadResult Read(WorksheetPart worksheet)
        {
            using var reader = OpenXmlReader.Create(worksheet);
            var more = reader.Read();
            while (more && rejection == SpreadsheetRejection.None)
            {
                if (reader.ElementType == typeof(PhoneticRun) && reader.IsStartElement)
                {
                    reader.Skip();
                    more = !reader.EOF;
                    continue;
                }

                Visit(reader);
                more = reader.Read();
            }

            if (rejection == SpreadsheetRejection.None)
            {
                EndRow();
            }

            return rejection == SpreadsheetRejection.None
                ? new SpreadsheetReadResult(SpreadsheetRejection.None, header, rows)
                : SpreadsheetReadResult.Rejected(rejection);
        }

        private void Visit(OpenXmlReader reader)
        {
            var type = reader.ElementType;
            if (type == typeof(Row))
            {
                if (reader.IsStartElement)
                {
                    StartRow(reader);
                }
                else
                {
                    EndRow();
                }
            }
            else if (type == typeof(Cell))
            {
                if (reader.IsStartElement)
                {
                    StartCell(reader);
                }
                else
                {
                    EndCell();
                }
            }
            else if (!cellOpen || !reader.IsStartElement)
            {
                return;
            }
            else if (type == typeof(CellFormula))
            {
                cellFormula = true;
            }
            else if (type == typeof(CellValue))
            {
                cellValue = reader.GetText();
            }
            else if (type == typeof(Text))
            {
                (cellInline ??= new StringBuilder()).Append(reader.GetText());
            }
        }

        private void StartRow(OpenXmlReader reader)
        {
            EndRow();
            if (rejection != SpreadsheetRejection.None)
            {
                return;
            }

            var number = rowNumber + 1;
            foreach (var attribute in reader.Attributes)
            {
                if (attribute.LocalName == "r")
                {
                    number =
                        long.TryParse(attribute.Value, NumberStyles.None, Invariant, out var n)
                        && n is > 0 and <= MaxRowNumber
                            ? (int)n
                            : -1;
                }
            }

            // Satır numarası geri gidemez, yinelenemez, sınırı aşamaz (review 1 L-5).
            if (number <= rowNumber)
            {
                rejection = SpreadsheetRejection.NotXlsx;
                return;
            }

            rowNumber = number;
            previousColumn = 0;
            rowCells = new Dictionary<string, SpreadsheetCell>(StringComparer.Ordinal);
        }

        private void EndRow()
        {
            EndCell();
            if (rowCells is null || rejection != SpreadsheetRejection.None)
            {
                return;
            }

            var cells = rowCells;
            rowCells = null;
            if (cells.Count == 0)
            {
                return;
            }

            var row = new SpreadsheetRow(rowNumber, cells);
            if (header is null)
            {
                header = row;
                return;
            }

            if (rows.Count == limits.MaxDataRows)
            {
                rejection = SpreadsheetRejection.TooManyRows;
                return;
            }

            rows.Add(row);
        }

        private void StartCell(OpenXmlReader reader)
        {
            EndCell();
            if (rejection != SpreadsheetRejection.None)
            {
                return;
            }

            if (rowCells is null)
            {
                rejection = SpreadsheetRejection.NotXlsx;
                return;
            }

            var column = previousColumn + 1;
            cellType = null;
            cellStyle = 0;
            foreach (var attribute in reader.Attributes)
            {
                switch (attribute.LocalName)
                {
                    case "r":
                        column = ColumnIndex(attribute.Value ?? string.Empty);
                        break;
                    case "t":
                        cellType = attribute.Value;
                        break;
                    case "s":
                        cellStyle = int.TryParse(
                            attribute.Value,
                            NumberStyles.None,
                            Invariant,
                            out var s
                        )
                            ? s
                            : 0;
                        break;
                }
            }

            // Sütun geri gidemez, yinelenemez, XFD'yi aşamaz (review 1 L-5).
            if (column <= previousColumn || column > MaxColumnNumber)
            {
                rejection = SpreadsheetRejection.NotXlsx;
                return;
            }

            previousColumn = column;
            cellColumn = ColumnName(column);
            cellOpen = true;
            cellFormula = false;
            cellValue = null;
            cellInline = null;
        }

        private void EndCell()
        {
            if (!cellOpen || rowCells is null)
            {
                cellOpen = false;
                return;
            }

            cellOpen = false;
            SpreadsheetCell cell;
            if (cellFormula)
            {
                cell = new SpreadsheetCell(string.Empty, true);
            }
            else
            {
                var (text, kind) = Text();

                // Yalnız boşluk içeren hücre boştur (review 1 L-3).
                if (string.IsNullOrWhiteSpace(text))
                {
                    return;
                }

                cell = new SpreadsheetCell(text, false, kind);
            }

            if (rowCells.Count >= limits.MaxCellsPerRow || totalCells >= limits.MaxCells)
            {
                rejection = SpreadsheetRejection.TooLarge;
                return;
            }

            rowCells[cellColumn] = cell;
            totalCells++;
        }

        private (string Text, SpreadsheetCellKind Kind) Text()
        {
            var raw = cellValue ?? string.Empty;
            switch (cellType)
            {
                case "s":
                    return (
                        shared[int.Parse(raw, NumberStyles.None, Invariant)],
                        SpreadsheetCellKind.Text
                    );
                case "inlineStr":
                    return (cellInline?.ToString() ?? string.Empty, SpreadsheetCellKind.Text);
                case "b":
                    return (raw == "1" ? "DOĞRU" : "YANLIŞ", SpreadsheetCellKind.Boolean);
                case "d":
                    return (
                        DateTime
                            .Parse(raw, Invariant, DateTimeStyles.RoundtripKind)
                            .ToString("dd.MM.yyyy", Invariant),
                        SpreadsheetCellKind.Date
                    );
                case "str" or "e":
                    return (raw, SpreadsheetCellKind.Text);
            }

            if (raw.Length == 0)
            {
                return (string.Empty, SpreadsheetCellKind.Text);
            }

            var isDate = cellStyle < dateFormats.Count && dateFormats[cellStyle];
            var number = double.Parse(raw, NumberStyles.Float, Invariant);

            // Tarih biçimi yalnız geçerli OLE tarih aralığında (alt sınır dışlayıcı: FromOADate(-657435) atar; 0022
            // review 1 I-3); dışındaysa sayı metni (0021 review 1 L-2).
            if (isDate && number is > -657_435 and < 2_958_466)
            {
                return (
                    DateTime.FromOADate(number).ToString("dd.MM.yyyy", Invariant),
                    SpreadsheetCellKind.Date
                );
            }

            return (
                decimal.TryParse(raw, NumberStyles.Float, Invariant, out var value)
                    ? value.ToString(Invariant)
                    : raw,
                SpreadsheetCellKind.Number
            );
        }

        private static int ColumnIndex(string reference)
        {
            var index = 0;
            foreach (var c in reference)
            {
                if (!char.IsAsciiLetter(c))
                {
                    break;
                }

                index = (index * 26) + (char.ToUpperInvariant(c) - 'A' + 1);
                if (index > MaxColumnNumber)
                {
                    return MaxColumnNumber + 1;
                }
            }

            return index;
        }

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
}
