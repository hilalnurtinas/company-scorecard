using CompanyScorecard.Application.Common.Import;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace CompanyScorecard.Infrastructure.Import;

/// <summary>
/// Aktarım şablonu (spec 0021 Req 2): tek sayfa, ilk satırda başlıklar (satır içi dize). Başlıklar sabit ürün
/// metnidir, kullanıcı verisi içermez; bu yüzden formül öneki kaçışı gerekmez.
/// </summary>
public sealed class OpenXmlSpreadsheetWriter : ISpreadsheetWriter
{
    public byte[] Template(string sheetName, IReadOnlyList<string> headers)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sheetName);
        ArgumentNullException.ThrowIfNull(headers);
        using var stream = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbook = document.AddWorkbookPart();
            workbook.Workbook = new Workbook();
            var worksheet = workbook.AddNewPart<WorksheetPart>();
            var row = new Row { RowIndex = 1 };
            for (var i = 0; i < headers.Count; i++)
            {
                row.Append(
                    new Cell
                    {
                        CellReference = $"{(char)('A' + i)}1",
                        DataType = CellValues.InlineString,
                        InlineString = new InlineString(new Text(headers[i])),
                    }
                );
            }

            var columns = new Columns(
                new Column
                {
                    Min = 1,
                    Max = (uint)Math.Max(headers.Count, 1),
                    Width = 28,
                    CustomWidth = true,
                }
            );
            worksheet.Worksheet = new Worksheet(columns, new SheetData(row));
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
}
