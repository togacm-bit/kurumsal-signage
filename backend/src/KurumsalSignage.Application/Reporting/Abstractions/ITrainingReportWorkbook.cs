namespace KurumsalSignage.Application.Reporting.Abstractions;

/// <summary>Tek eğitim oturumu raporunu Excel (.xlsx) baytlarına çevirir (spec 0013 R-3).</summary>
public interface ITrainingReportWorkbook
{
    byte[] Create(TrainingReportDetailView report);
}
