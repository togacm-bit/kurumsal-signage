using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using KurumsalSignage.Application.Quiz;
using KurumsalSignage.Application.Quiz.Abstractions;

namespace KurumsalSignage.Infrastructure.Excel;

/// <summary>
/// Soru bankası Excel (.xlsx) şablonu ve okuyucusu (spec 0010 R-3). Şablon başlık satırı
/// <c>Soru, A–F, Doğru Cevap, Süre (sn)</c> taşır; okuyucu ilk çalışma sayfasını paylaşılan
/// (shared string) ve satır içi (inline string) metinlerle ve sayısal hücrelerle okur.
/// Belge parça boyutu <c>MaxCharactersInPart</c> ile sınırlanır (plan 0010 A-3).
/// </summary>
public sealed class OpenXmlQuizWorkbook : IQuizWorkbook
{
    public const long MaxCharactersPerPart = 5_000_000;

    public static readonly IReadOnlyList<string> Headers =
    [
        "Soru", "A", "B", "C", "D", "E", "F", "Doğru Cevap", "Süre (sn)"
    ];

    public byte[] CreateTemplate()
    {
        using var stream = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbookPart = document.AddWorkbookPart();
            workbookPart.Workbook = new Workbook();
            var sheets = workbookPart.Workbook.AppendChild(new Sheets());
            var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
            var sheetData = new SheetData();
            var headerRow = new Row { RowIndex = 1 };
            for (var index = 0; index < Headers.Count; index++)
            {
                var cell = new Cell
                {
                    CellReference = $"{(char)('A' + index)}1",
                    DataType = CellValues.InlineString
                };
                cell.Append(new InlineString(new Text(Headers[index]) { Space = SpaceProcessingModeValues.Preserve }));
                headerRow.Append(cell);
            }

            sheetData.Append(headerRow);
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

    public QuizWorkbookReadResult Read(Stream content)
    {
        try
        {
            var settings = new OpenSettings { MaxCharactersInPart = MaxCharactersPerPart };
            using var document = SpreadsheetDocument.Open(content, false, settings);
            var workbookPart = document.WorkbookPart;
            var sheet = workbookPart?.Workbook?.Sheets?.Elements<Sheet>().FirstOrDefault();
            if (workbookPart is null || sheet?.Id?.Value is null)
            {
                return new QuizWorkbookReadResult(QuizWorkbookStatus.InvalidWorkbook, []);
            }

            if (workbookPart.GetPartById(sheet.Id.Value) is not WorksheetPart worksheetPart)
            {
                return new QuizWorkbookReadResult(QuizWorkbookStatus.InvalidWorkbook, []);
            }

            var sharedStrings = workbookPart.SharedStringTablePart?.SharedStringTable
                ?.Elements<SharedStringItem>()
                .Select(item => item.InnerText)
                .ToList() ?? [];

            var sheetData = worksheetPart.Worksheet?.GetFirstChild<SheetData>();
            if (sheetData is null)
            {
                return new QuizWorkbookReadResult(QuizWorkbookStatus.InvalidWorkbook, []);
            }

            var rows = new List<(int RowNumber, string?[] Cells)>();
            var sequentialRow = 0;
            foreach (var row in sheetData.Elements<Row>())
            {
                sequentialRow++;
                var rowNumber = row.RowIndex?.Value is { } rowIndex ? (int)rowIndex : sequentialRow;
                var cells = new string?[Headers.Count];
                var sequentialColumn = 0;
                foreach (var cell in row.Elements<Cell>())
                {
                    sequentialColumn++;
                    var columnIndex = ColumnIndexFromReference(cell.CellReference?.Value) ?? sequentialColumn;
                    if (columnIndex < 1 || columnIndex > Headers.Count)
                    {
                        continue;
                    }

                    cells[columnIndex - 1] = ReadCell(cell, sharedStrings);
                }

                if (cells.Any(value => !string.IsNullOrWhiteSpace(value)))
                {
                    rows.Add((rowNumber, cells));
                }
            }

            if (rows.Count == 0)
            {
                return new QuizWorkbookReadResult(QuizWorkbookStatus.InvalidHeaders, []);
            }

            var header = rows[0];
            for (var index = 0; index < Headers.Count; index++)
            {
                if (!string.Equals(
                        (header.Cells[index] ?? string.Empty).Trim(),
                        Headers[index],
                        StringComparison.OrdinalIgnoreCase))
                {
                    return new QuizWorkbookReadResult(QuizWorkbookStatus.InvalidHeaders, []);
                }
            }

            var dataRows = rows.Skip(1).ToList();
            if (dataRows.Count > QuizQuestionRules.ImportMaxRows)
            {
                return new QuizWorkbookReadResult(QuizWorkbookStatus.TooManyRows, []);
            }

            var result = dataRows
                .Select(row => new QuizWorkbookRow(
                    row.RowNumber,
                    row.Cells[0],
                    row.Cells[1],
                    row.Cells[2],
                    row.Cells[3],
                    row.Cells[4],
                    row.Cells[5],
                    row.Cells[6],
                    row.Cells[7],
                    row.Cells[8]))
                .ToList();
            return new QuizWorkbookReadResult(QuizWorkbookStatus.Ok, result);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Bozuk/sınır dışı çalışma kitabı: istemciye Türkçe hata döner, istisna sızmaz.
            return new QuizWorkbookReadResult(QuizWorkbookStatus.InvalidWorkbook, []);
        }
    }

    private static string? ReadCell(Cell cell, IReadOnlyList<string> sharedStrings)
    {
        string? raw;
        if (cell.DataType?.Value == CellValues.SharedString)
        {
            var indexText = cell.CellValue?.Text ?? cell.InlineString?.InnerText;
            raw = int.TryParse(indexText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index)
                && index >= 0
                && index < sharedStrings.Count
                ? sharedStrings[index]
                : null;
        }
        else if (cell.DataType?.Value == CellValues.InlineString)
        {
            raw = cell.InlineString?.InnerText ?? cell.CellValue?.Text;
        }
        else
        {
            raw = cell.CellValue?.Text;
        }

        return raw?.Trim();
    }

    private static int? ColumnIndexFromReference(string? reference)
    {
        if (string.IsNullOrEmpty(reference))
        {
            return null;
        }

        var column = 0;
        foreach (var character in reference)
        {
            if (!char.IsLetter(character))
            {
                break;
            }

            column = (column * 26) + (char.ToUpperInvariant(character) - 'A' + 1);
        }

        return column > 0 ? column : null;
    }
}
