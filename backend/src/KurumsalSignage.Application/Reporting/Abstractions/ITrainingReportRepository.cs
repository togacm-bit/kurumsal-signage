using KurumsalSignage.Domain.Training;

namespace KurumsalSignage.Application.Reporting.Abstractions;

/// <summary>Bitmiş eğitim oturumu listesi satırı (salt-okunur projeksiyon).</summary>
public sealed record TrainingReportSummaryRow(
    Guid SessionId,
    string Title,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset EndedAtUtc,
    int ParticipantCount,
    int TotalDurationSeconds);

/// <summary>Tek bitmiş eğitim oturumunun rapor için salt-okunur kaynağı.</summary>
public sealed record TrainingReportDetailRow(
    Guid SessionId,
    string Title,
    string? Description,
    IReadOnlyList<string> EquipmentIds,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset EndedAtUtc,
    IReadOnlyList<TrainingParticipation> Participations);

/// <summary>Reporting modülünün eğitim tabloları üzerindeki salt-okunur projeksiyonu (spec 0013 R-1..R-2).</summary>
public interface ITrainingReportRepository
{
    Task<IReadOnlyList<TrainingReportSummaryRow>> ListEndedAsync(int limit, CancellationToken cancellationToken);

    Task<TrainingReportDetailRow?> FindEndedDetailAsync(Guid sessionId, CancellationToken cancellationToken);
}
