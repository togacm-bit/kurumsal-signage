using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using KurumsalSignage.Application.Reporting;
using KurumsalSignage.Application.Reporting.Abstractions;

namespace KurumsalSignage.Infrastructure.Excel;

/// <summary>
/// Tek sınav raporunu üç sayfalı .xlsx dosyasına yazar (spec 0012 R-3). Tüm zamanlar
/// Europe/Istanbul dd.MM.yyyy HH:mm biçimine çevrilir; ortalama virgüllü iki ondalıktır.
/// Serbest metin hücreleri daima InlineString yazılır: =, +, -, @ ile başlasa da Excel'de
/// formül olarak yorumlanmaz ve değer aynen korunur.
/// </summary>
public sealed class OpenXmlQuizReportWorkbook : IQuizReportWorkbook
{
    public static readonly IReadOnlyList<string> ParticipantHeaders =
    [
        "Ad Soyad", "Doğru", "Toplam Soru", "Katılım Zamanı"
    ];

    public static readonly IReadOnlyList<string> DistributionHeaders =
    [
        "Sıra", "Soru", "Doğru Cevap", "Doğru Cevap Veren", "Seçenek", "Seçenek Metni", "Cevap Sayısı"
    ];

    public byte[] Create(QuizReportDetailView report)
    {
        if (report is null)
        {
            throw new ArgumentNullException(nameof(report));
        }

        using var stream = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbookPart = document.AddWorkbookPart();
            workbookPart.Workbook = new Workbook();
            var sheets = workbookPart.Workbook.AppendChild(new Sheets());

            AddSheet(workbookPart, sheets, "Özet", 1, BuildSummaryRows(report));
            AddSheet(workbookPart, sheets, "Katılımcı Sonuçları", 2, BuildParticipantRows(report));
            AddSheet(workbookPart, sheets, "Soru Bazlı Dağılım", 3, BuildDistributionRows(report));

            workbookPart.Workbook.Save();
        }

        return stream.ToArray();
    }

    private static List<List<Cell>> BuildSummaryRows(QuizReportDetailView report) =>
    [
        [TextCell("Başlangıç"), TextCell(QuizReportRules.FormatIstanbul(report.StartedAtUtc))],
        [TextCell("Bitiş"), TextCell(QuizReportRules.FormatIstanbul(report.EndedAtUtc))],
        [TextCell("Soru Sayısı"), NumberCell(report.QuestionCount)],
        [TextCell("Katılımcı Sayısı"), NumberCell(report.ParticipantCount)],
        [TextCell("Ortalama Doğru"), TextCell(QuizReportRules.FormatAverage(report.AverageCorrect))]
    ];

    private static List<List<Cell>> BuildParticipantRows(QuizReportDetailView report)
    {
        var rows = new List<List<Cell>>
        {
            ParticipantHeaders.Select(TextCell).ToList()
        };
        foreach (var participant in report.Participants)
        {
            rows.Add(
            [
                TextCell(participant.DisplayName),
                NumberCell(participant.CorrectCount),
                NumberCell(participant.TotalQuestions),
                TextCell(QuizReportRules.FormatIstanbul(participant.JoinedAtUtc))
            ]);
        }

        return rows;
    }

    private static List<List<Cell>> BuildDistributionRows(QuizReportDetailView report)
    {
        var rows = new List<List<Cell>>
        {
            DistributionHeaders.Select(TextCell).ToList()
        };
        foreach (var question in report.Questions)
        {
            foreach (var option in question.Options)
            {
                rows.Add(
                [
                    NumberCell(question.Order),
                    TextCell(question.Text),
                    TextCell(question.CorrectAnswer),
                    NumberCell(question.CorrectAnswerCount),
                    TextCell(QuizQuestionLetter(option.OptionIndex)),
                    TextCell(option.Text),
                    NumberCell(option.AnswerCount)
                ]);
            }
        }

        return rows;
    }

    private static string QuizQuestionLetter(int optionIndex) =>
        ((char)('A' + optionIndex)).ToString();

    private static void AddSheet(
        WorkbookPart workbookPart,
        Sheets sheets,
        string name,
        uint sheetId,
        IReadOnlyList<IReadOnlyList<Cell>> rows)
    {
        var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
        var sheetData = new SheetData();
        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var row = new Row { RowIndex = (uint)(rowIndex + 1) };
            for (var columnIndex = 0; columnIndex < rows[rowIndex].Count; columnIndex++)
            {
                var cell = rows[rowIndex][columnIndex];
                cell.CellReference = $"{ColumnName(columnIndex)}{rowIndex + 1}";
                row.Append(cell);
            }

            sheetData.Append(row);
        }

        worksheetPart.Worksheet = new Worksheet(sheetData);
        sheets.Append(new Sheet
        {
            Id = workbookPart.GetIdOfPart(worksheetPart),
            SheetId = sheetId,
            Name = name
        });
    }

    private static string ColumnName(int index)
    {
        var name = string.Empty;
        var value = index + 1;
        while (value > 0)
        {
            var remainder = (value - 1) % 26;
            name = (char)('A' + remainder) + name;
            value = (value - 1) / 26;
        }

        return name;
    }

    private static Cell TextCell(string value)
    {
        var cell = new Cell { DataType = CellValues.InlineString };
        cell.Append(new InlineString(new Text(value) { Space = SpaceProcessingModeValues.Preserve }));
        return cell;
    }

    private static Cell NumberCell(int value)
    {
        var cell = new Cell { DataType = CellValues.Number };
        cell.Append(new CellValue(value.ToString(CultureInfo.InvariantCulture)));
        return cell;
    }
}
