using System.Globalization;
using CompanyScorecard.Application.Common.Import;
using CompanyScorecard.Domain.Customers;

namespace CompanyScorecard.Application.Features.Imports;

/// <summary>Başlık eşleme sonucu: alan → sütun harfi, okunmayan sütunlar ya da dosya hatası iletisi.</summary>
public sealed record ImportHeaderMap(
    IReadOnlyDictionary<string, string>? Columns,
    IReadOnlyList<string> Ignored,
    string? Error
);

/// <summary>
/// Aktarım dosyalarının ortak başlık eşlemesi (spec 0021 Req 4, spec 0022 Req 3): başlıklar Türkçe büyük/küçük harf
/// ve boşluk farkı gözetmeden eşleşir, sıra serbest; çift başlık ve eksik zorunlu başlık dosya hatasıdır; tanınmayan
/// sütunlar okunmaz ve en çok 20 adla söylenir (0021 review 1 L-6).
/// </summary>
public static class ImportHeaders
{
    public const int MaxIgnoredColumns = 20;

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public static ImportHeaderMap Map(
        SpreadsheetRow header,
        IReadOnlyList<string> known,
        IReadOnlyList<string> required
    )
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(known);
        ArgumentNullException.ThrowIfNull(required);
        var byKey = known.ToDictionary(Key, h => h, StringComparer.Ordinal);
        var columns = new Dictionary<string, string>(StringComparer.Ordinal);
        List<string> ignored = [];
        foreach (var (column, cell) in header.Cells.OrderBy(c => ColumnOrder(c.Key)))
        {
            var text = CustomerText.Normalize(cell.Text);
            if (cell.IsFormula || text.Length == 0)
            {
                continue;
            }

            if (!byKey.TryGetValue(Key(text), out var field))
            {
                ignored.Add(text);
                continue;
            }

            if (!columns.TryAdd(field, column))
            {
                return new ImportHeaderMap(
                    null,
                    [],
                    $"Başlık satırında '{field}' iki kez geçiyor."
                );
            }
        }

        if (ignored.Count > MaxIgnoredColumns)
        {
            var rest = ignored.Count - MaxIgnoredColumns;
            ignored =
            [
                .. ignored.Take(MaxIgnoredColumns),
                $"ve {rest.ToString(CultureInfo.InvariantCulture)} sütun daha",
            ];
        }

        var missing = required.FirstOrDefault(r => !columns.ContainsKey(r));
        return missing is null
            ? new ImportHeaderMap(columns, ignored, null)
            : new ImportHeaderMap(null, [], $"Başlık satırında {missing} sütunu yok.");
    }

    /// <summary>Sütun harfinin sırası (A=1, Z=26, AA=27); hücre adresinden de (<c>C14</c>) okur.</summary>
    public static int ColumnOrder(string reference) =>
        reference
            .TakeWhile(char.IsAsciiLetter)
            .Aggregate(0, (acc, c) => (acc * 26) + (char.ToUpperInvariant(c) - 'A' + 1));

    private static string Key(string header) => CustomerText.Normalize(header).ToLower(Turkish);
}
