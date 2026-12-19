using KurumsalSignage.Application.Audit.Abstractions;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Reporting.Abstractions;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Application.Training;
using KurumsalSignage.Domain.Audit;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Training;

namespace KurumsalSignage.Application.Reporting;

/// <summary>
/// Bitmiş eğitim (toolbox) oturumu raporları (spec 0013 R-1..R-6). Yalnız
/// <see cref="Permission.ManageTraining"/> rolleri erişir. Detay görüntüleme ve Excel indirme
/// denetim kaydına yazılır; liste loglanmaz; audit yazımı başarısız olursa sonuç dönmez.
/// </summary>
public sealed class TrainingReportService
{
    private static readonly Comparer<string> TurkishNameComparer =
        Comparer<string>.Create(QuizReportRules.CompareTurkishNames);

    private readonly ITrainingReportRepository _repository;
    private readonly IAuditLogRepository _auditLog;
    private readonly ITrainingReportWorkbook _workbook;
    private readonly TimeProvider _clock;

    public TrainingReportService(
        ITrainingReportRepository repository,
        IAuditLogRepository auditLog,
        ITrainingReportWorkbook workbook,
        TimeProvider clock)
    {
        _repository = repository;
        _auditLog = auditLog;
        _workbook = workbook;
        _clock = clock;
    }

    public async Task<ServiceResult<TrainingReportListView>> ListAsync(
        TrainingActor actor,
        CancellationToken cancellationToken)
    {
        if (!IsManager(actor))
        {
            return ServiceResult<TrainingReportListView>.Failure(TrainingReportErrors.Forbidden());
        }

        var rows = await _repository.ListEndedAsync(TrainingReportRules.MaxSessions, cancellationToken);
        var sessions = rows
            .OrderByDescending(row => row.EndedAtUtc)
            .ThenByDescending(row => row.StartedAtUtc)
            .ThenBy(row => row.SessionId)
            .Select(row => new TrainingReportSessionListItem(
                row.SessionId,
                row.Title,
                row.StartedAtUtc,
                row.EndedAtUtc,
                row.ParticipantCount,
                row.TotalDurationSeconds))
            .ToList();
        return ServiceResult<TrainingReportListView>.Success(new TrainingReportListView(sessions));
    }

    public async Task<ServiceResult<TrainingReportDetailView>> GetDetailAsync(
        TrainingActor actor,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        if (!IsManager(actor))
        {
            return ServiceResult<TrainingReportDetailView>.Failure(TrainingReportErrors.Forbidden());
        }

        var detail = await BuildDetailAsync(sessionId, cancellationToken);
        if (!detail.Succeeded)
        {
            return detail;
        }

        var auditError = await AppendAuditAsync(
            actor.UserId,
            AuditLogEntry.TrainingReportView,
            sessionId,
            cancellationToken);
        return auditError is null
            ? detail
            : ServiceResult<TrainingReportDetailView>.Failure(auditError);
    }

    public async Task<ServiceResult<TrainingReportExportFile>> ExportAsync(
        TrainingActor actor,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        if (!IsManager(actor))
        {
            return ServiceResult<TrainingReportExportFile>.Failure(TrainingReportErrors.Forbidden());
        }

        var detail = await BuildDetailAsync(sessionId, cancellationToken);
        if (!detail.Succeeded)
        {
            return ServiceResult<TrainingReportExportFile>.Failure(detail.Error!);
        }

        var report = detail.Value!;
        var content = _workbook.Create(report);
        var auditError = await AppendAuditAsync(
            actor.UserId,
            AuditLogEntry.TrainingReportExport,
            sessionId,
            cancellationToken);
        if (auditError is not null)
        {
            return ServiceResult<TrainingReportExportFile>.Failure(auditError);
        }

        return ServiceResult<TrainingReportExportFile>.Success(new TrainingReportExportFile(
            content,
            TrainingReportRules.ExportFileName(report.StartedAtUtc),
            QuizReportRules.ExcelContentType));
    }

    private async Task<ServiceResult<TrainingReportDetailView>> BuildDetailAsync(
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        if (sessionId == Guid.Empty)
        {
            return ServiceResult<TrainingReportDetailView>.Failure(TrainingReportErrors.InvalidRequest());
        }

        var row = await _repository.FindEndedDetailAsync(sessionId, cancellationToken);
        if (row is null)
        {
            return ServiceResult<TrainingReportDetailView>.Failure(TrainingReportErrors.SessionNotFound());
        }

        var participants = row.Participations
            .Select(participation =>
            {
                var endedWithSession = participation.LeftAtUtc is null
                    || participation.LeftAtUtc == row.EndedAtUtc;
                return new TrainingReportParticipantView(
                    participation.UserId,
                    participation.DisplayName,
                    participation.JoinedAtUtc,
                    endedWithSession ? null : participation.LeftAtUtc,
                    participation.DurationSeconds(row.EndedAtUtc));
            })
            .OrderBy(participant => participant.DisplayName, TurkishNameComparer)
            .ThenBy(participant => participant.JoinedAtUtc)
            .ThenBy(participant => participant.UserId)
            .ToList();

        var equipmentIds = row.EquipmentIds.ToHashSet(StringComparer.Ordinal);
        var equipmentNames = TrainingEquipmentCatalog.All
            .Where(equipment => equipmentIds.Contains(equipment.Id))
            .Select(equipment => equipment.Name)
            .ToList();
        var totalDuration = participants.Sum(participant => participant.DurationSeconds);
        var detail = new TrainingReportDetailView(
            row.SessionId,
            row.Title,
            row.Description,
            equipmentNames,
            row.StartedAtUtc,
            row.EndedAtUtc,
            participants.Count,
            totalDuration,
            participants);
        return ServiceResult<TrainingReportDetailView>.Success(detail);
    }

    private async Task<ServiceError?> AppendAuditAsync(
        Guid actorUserId,
        string action,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        try
        {
            var entry = AuditLogEntry.Create(
                actorUserId,
                action,
                AuditLogEntry.TrainingReportEntityType,
                sessionId,
                _clock.GetUtcNow().ToUniversalTime());
            await _auditLog.AppendAsync(entry, cancellationToken);
            return null;
        }
        catch (SignageConflictException)
        {
            return TrainingReportErrors.OperationConflict();
        }
    }

    private static bool IsManager(TrainingActor actor) =>
        RolePermissions.Has(actor.Role, Permission.ManageTraining);
}
