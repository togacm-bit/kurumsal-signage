using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using KurumsalSignage.Application.Reporting;
using KurumsalSignage.Application.Reporting.Abstractions;

namespace KurumsalSignage.Infrastructure.Excel;

/// <summary>
/// Tek eğitim oturumu raporunu iki sayfalı .xlsx dosyasına yazar (spec 0013 R-3). Zamanlar
/// Europe/Istanbul dd.MM.yyyy HH:mm, süreler X dk Y sn metnidir. Serbest metin + zaman/süre
/// hücreleri daima InlineString yazılır; yalnız Katılımcı Sayısı sayısal hücredir.
/// </summary>
public sealed class OpenXmlTrainingReportWorkbook : ITrainingReportWorkbook
{
    public static readonly IReadOnlyList<string> ParticipantHeaders =
    [
        "Ad Soyad", "Katılım Zamanı", "Ayrılma Zamanı", "Katılım Süresi"
    ];

    public byte[] Create(TrainingReportDetailView report)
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
            AddSheet(workbookPart, sheets, "Katılımcılar", 2, BuildParticipantRows(report));

            workbookPart.Workbook.Save();
        }

        return stream.ToArray();
    }

    private static List<List<Cell>> BuildSummaryRows(TrainingReportDetailView report) =>
    [
        [TextCell("Başlık"), TextCell(report.Title)],
        [TextCell("Açıklama"), TextCell(string.IsNullOrWhiteSpace(report.Description) ? "—" : report.Description)],
        [TextCell("Ekipmanlar"), TextCell(string.Join(", ", report.EquipmentNames))],
        [TextCell("Başlangıç"), TextCell(QuizReportRules.FormatIstanbul(report.StartedAtUtc))],
        [TextCell("Bitiş"), TextCell(QuizReportRules.FormatIstanbul(report.EndedAtUtc))],
        [TextCell("Katılımcı Sayısı"), NumberCell(report.ParticipantCount)],
        [TextCell("Toplam Katılım Süresi"), TextCell(TrainingReportRules.FormatDuration(report.TotalDurationSeconds))]
    ];

    private static List<List<Cell>> BuildParticipantRows(TrainingReportDetailView report)
    {
        var rows = new List<List<Cell>>
        {
            ParticipantHeaders.Select(TextCell).ToList()
        };
        foreach (var participant in report.Participants)
        {
            var leftAt = participant.LeftAtUtc ?? report.EndedAtUtc;
            rows.Add(
            [
                TextCell(participant.DisplayName),
                TextCell(QuizReportRules.FormatIstanbul(participant.JoinedAtUtc)),
                TextCell(QuizReportRules.FormatIstanbul(leftAt)),
                TextCell(TrainingReportRules.FormatDuration(participant.DurationSeconds))
            ]);
        }

        return rows;
    }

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
