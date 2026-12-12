using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Import;

namespace CompanyScorecard.Application.Features.Imports;

/// <summary>Okunmuş ve başlığı eşlenmiş dosya: veri satırları, alan → sütun harfi ve okunmayan sütunlar.</summary>
public sealed record ImportSheet(
    IReadOnlyList<SpreadsheetRow> Rows,
    IReadOnlyDictionary<string, string> Columns,
    IReadOnlyList<string> Ignored
);

/// <summary>
/// Aktarım dosyasının ortak okunması (spec 0021 Req 3–5, spec 0022 Req 3): boyut, okuyucunun reddi, başlık satırı ve
/// başlık eşleme. Dosya bütünüyle reddedilirse <see cref="ImportFileRejectedException"/>; iletiler iki aktarımda aynı.
/// </summary>
public static class ImportFile
{
    public const long MaxFileBytes = 5L * 1024 * 1024;
    public const int MaxErrors = 200;

    public const string UnreadableMessage =
        "Dosya okunamadı. Yalnız .xlsx biçiminde, makrosuz Excel dosyası yükleyin.";
    public const string TooLargeMessage = "Dosya 5 MB'tan büyük.";
    public const string TooManyRowsMessage = "Dosyada 10.000'den fazla satır var.";
    public const string NoRowsMessage = "Dosyada aktarılacak satır yok.";

    public static ImportSheet Read(
        ISpreadsheetReader reader,
        Stream file,
        long length,
        IReadOnlyList<string> known,
        IReadOnlyList<string> required
    )
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(file);
        if (length > MaxFileBytes)
        {
            throw new ImportFileRejectedException(TooLargeMessage);
        }

        var read = reader.Read(file, SpreadsheetLimits.Default);
        switch (read.Rejection)
        {
            case SpreadsheetRejection.None:
                break;
            case SpreadsheetRejection.TooManyRows:
                throw new ImportFileRejectedException(TooManyRowsMessage);
            default:
                throw new ImportFileRejectedException(UnreadableMessage);
        }

        if (read.Header is null)
        {
            throw new ImportFileRejectedException(NoRowsMessage);
        }

        var map = ImportHeaders.Map(read.Header, known, required);
        if (map.Error is not null || map.Columns is null)
        {
            throw new ImportFileRejectedException(map.Error ?? NoRowsMessage);
        }

        return new ImportSheet(read.Rows, map.Columns, map.Ignored);
    }

    /// <summary>Hataları satır ve sütun sırasıyla dizer; ilk <see cref="MaxErrors"/> ve kalan sayısı.</summary>
    public static (IReadOnlyList<T> First, int More) Cap<T>(
        IEnumerable<(int Row, string Cell, T Item)> items
    )
    {
        var ordered = items
            .OrderBy(e => e.Row)
            .ThenBy(e => ImportHeaders.ColumnOrder(e.Cell))
            .Select(e => e.Item)
            .ToList();
        return ([.. ordered.Take(MaxErrors)], Math.Max(0, ordered.Count - MaxErrors));
    }
}
