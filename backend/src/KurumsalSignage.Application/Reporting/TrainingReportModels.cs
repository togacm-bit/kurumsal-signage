using KurumsalSignage.Application.Identity;

namespace KurumsalSignage.Application.Reporting;

public sealed record TrainingReportSessionListItem(
    Guid SessionId,
    string Title,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset EndedAtUtc,
    int ParticipantCount,
    int TotalDurationSeconds);

public sealed record TrainingReportListView(IReadOnlyList<TrainingReportSessionListItem> Sessions);

public sealed record TrainingReportParticipantView(
    Guid UserId,
    string DisplayName,
    DateTimeOffset JoinedAtUtc,
    DateTimeOffset? LeftAtUtc,
    int DurationSeconds);

public sealed record TrainingReportDetailView(
    Guid SessionId,
    string Title,
    string? Description,
    IReadOnlyList<string> EquipmentNames,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset EndedAtUtc,
    int ParticipantCount,
    int TotalDurationSeconds,
    IReadOnlyList<TrainingReportParticipantView> Participants);

public sealed record TrainingReportExportFile(byte[] Content, string FileName, string ContentType);

public static class TrainingReportRules
{
    public const int MaxSessions = 100;

    public static string FormatDuration(int seconds)
    {
        var clamped = Math.Max(0, seconds);
        return $"{clamped / 60} dk {clamped % 60} sn";
    }

    public static string ExportFileName(DateTimeOffset startedAtUtc) =>
        $"egitim-raporu-{QuizReportRules.ToIstanbul(startedAtUtc):yyyyMMdd-HHmm}.xlsx";
}

public static class TrainingReportErrors
{
    public static ServiceError Forbidden() =>
        new("forbidden", "Bu işlem için yetkiniz yok.");

    public static ServiceError SessionNotFound() =>
        new("training_report_not_found", "Eğitim bulunamadı.");

    public static ServiceError InvalidRequest() =>
        new("training_report_invalid_request", "Geçersiz istek.");

    public static ServiceError OperationConflict() =>
        new("operation_conflict", "İşlem yoğunluğu nedeniyle tamamlanamadı, lütfen tekrar deneyin.");
}
