using System.Globalization;
using CompanyScorecard.Application.Common.Import;

namespace CompanyScorecard.Application.Features.Imports;

/// <summary>
/// Aktarım hücrelerinin ortak okunması (spec 0022, 0023): tutar ve tarih. Sayı hücresi Excel'in hassasiyetiyle okunur;
/// tarih, tarih hücresi ya da <c>GG.AA.YYYY</c> metnidir.
/// </summary>
public static class ImportCells
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly string[] DateFormats = ["dd.MM.yyyy", "d.M.yyyy"];

    /// <summary>
    /// Tutar metni: metin hücresi olduğu gibi (alan kuralı denetler). Sayı hücresi 15 anlamlı basamakta okunur: Excel
    /// sayıyı XML'e 17 basamakla yazabilir (4,1 → <c>4.0999999999999996</c>); <c>(decimal)double</c> 15 basamağa
    /// yuvarlar (0022 review 1 H-1, Known traps). Gerçekten 3 ondalıklı değer (1,005) yine reddedilir.
    /// </summary>
    public static string AmountText(SpreadsheetCell? cell)
    {
        if (cell is null)
        {
            return string.Empty;
        }

        if (
            cell.Kind != SpreadsheetCellKind.Number
            || !double.TryParse(cell.Text, NumberStyles.Float, Invariant, out var number)
            || !double.IsFinite(number)
            || Math.Abs(number) >= (double)decimal.MaxValue
        )
        {
            return cell.Text;
        }

        return ((decimal)number).ToString(Turkish);
    }

    /// <summary>Tarih: tarih hücresi ya da <c>GG.AA.YYYY</c> metni; başka biçimde <c>false</c>.</summary>
    public static bool TryDate(SpreadsheetCell cell, out DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(cell);
        date = default;
        return cell.Kind is SpreadsheetCellKind.Date or SpreadsheetCellKind.Text
            && DateOnly.TryParseExact(
                cell.Text.Trim(),
                DateFormats,
                Invariant,
                DateTimeStyles.None,
                out date
            );
    }

    /// <summary>Tarih biçimi hatasının iletisi (alan adıyla).</summary>
    public static string DateFormatMessage(string header) =>
        $"{header} GG.AA.YYYY biçiminde olmalı.";
}
