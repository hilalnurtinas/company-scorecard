namespace CompanyScorecard.Application.Common.Import;

/// <summary>Aktarım şablonu üretir (spec 0021 Req 2): tek sayfa, yalnız başlık satırı.</summary>
public interface ISpreadsheetWriter
{
    byte[] Template(string sheetName, IReadOnlyList<string> headers);
}
