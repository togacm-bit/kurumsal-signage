using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace KurumsalSignage.IntegrationTests.Fixtures;

/// <summary>Quiz Excel testleri için OpenXml SDK ile .xlsx çalışma kitabı üretir.</summary>
public static class QuizWorkbookBuilder
{
    public static readonly string[] DefaultHeaders =
    [
        "Soru", "A", "B", "C", "D", "E", "F", "Doğru Cevap", "Süre (sn)"
    ];

    /// <summary>
    /// Her satır 9 hücrelik bir dizidir (Soru, A–F, Doğru Cevap, Süre). <c>null</c> hücre boş kalır.
    /// Son sütun sayısal ayrıştırılabiliyorsa sayısal hücre olarak yazılır. <paramref name="useSharedStrings"/>
    /// açıkken metin hücreleri Excel'in kendi kayıt biçimi gibi paylaşılan metin tablosunu kullanır.
    /// </summary>
    public static byte[] Build(
        IReadOnlyList<string?[]> rows,
        bool useSharedStrings = false,
        IReadOnlyList<string>? headers = null)
    {
        var effectiveHeaders = headers ?? DefaultHeaders;
        using var stream = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbookPart = document.AddWorkbookPart();
            workbookPart.Workbook = new Workbook();
            var sheets = workbookPart.Workbook.AppendChild(new Sheets());
            var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
            var sheetData = new SheetData();

            SharedStringTablePart? sharedStringTablePart = null;
            SharedStringTable? sharedStringTable = null;
            if (useSharedStrings)
            {
                sharedStringTablePart = workbookPart.AddNewPart<SharedStringTablePart>();
                sharedStringTable = new SharedStringTable();
                sharedStringTablePart.SharedStringTable = sharedStringTable;
            }

            var allRows = new List<IReadOnlyList<string?>> { effectiveHeaders };
            allRows.AddRange(rows);

            for (var rowIndex = 0; rowIndex < allRows.Count; rowIndex++)
            {
                var row = new Row { RowIndex = (uint)(rowIndex + 1) };
                var cells = allRows[rowIndex];
                for (var columnIndex = 0; columnIndex < cells.Count; columnIndex++)
                {
                    var value = cells[columnIndex];
                    if (value is null)
                    {
                        continue;
                    }

                    var reference = $"{(char)('A' + columnIndex)}{rowIndex + 1}";
                    Cell cell;
                    if (columnIndex == 8
                        && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                    {
                        cell = new Cell
                        {
                            CellReference = reference,
                            CellValue = new CellValue(value)
                        };
                    }
                    else if (useSharedStrings && sharedStringTable is not null)
                    {
                        var existing = sharedStringTable.Elements<SharedStringItem>().ToList()
                            .FindIndex(item => item.InnerText == value);
                        if (existing < 0)
                        {
                            sharedStringTable.Append(new SharedStringItem(
                                new Text(value) { Space = SpaceProcessingModeValues.Preserve }));
                            existing = sharedStringTable.Elements<SharedStringItem>().Count() - 1;
                        }

                        cell = new Cell
                        {
                            CellReference = reference,
                            DataType = CellValues.SharedString,
                            CellValue = new CellValue(existing.ToString(CultureInfo.InvariantCulture))
                        };
                    }
                    else
                    {
                        cell = new Cell
                        {
                            CellReference = reference,
                            DataType = CellValues.InlineString
                        };
                        cell.Append(new InlineString(new Text(value) { Space = SpaceProcessingModeValues.Preserve }));
                    }

                    row.Append(cell);
                }

                sheetData.Append(row);
            }

            worksheetPart.Worksheet = new Worksheet(sheetData);
            sheets.Append(new Sheet
            {
                Id = workbookPart.GetIdOfPart(worksheetPart),
                SheetId = 1,
                Name = "Sorular"
            });
            workbookPart.Workbook.Save();
        }

        return stream.ToArray();
    }
}
