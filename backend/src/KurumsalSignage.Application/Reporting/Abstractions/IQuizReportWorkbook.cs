namespace KurumsalSignage.Application.Reporting.Abstractions;

/// <summary>Tek sınav raporunu Excel (.xlsx) baytlarına çevirir (spec 0012 R-3).</summary>
public interface IQuizReportWorkbook
{
    byte[] Create(QuizReportDetailView report);
}
