using KurumsalSignage.Application.Audit.Abstractions;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Quiz;
using KurumsalSignage.Application.Reporting.Abstractions;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Domain.Audit;
using KurumsalSignage.Domain.Identity;

namespace KurumsalSignage.Application.Reporting;

/// <summary>
/// Bitmiş canlı sınav raporları (spec 0012 R-1..R-6). Yalnız <see cref="Permission.ManageQuiz"/>
/// rolleri erişir. Detay görüntüleme ve Excel indirme denetim kaydına yazılır; liste loglanmaz.
/// Audit yazımı başarısız olursa sonuç dönmez (fail-closed).
/// </summary>
public sealed class QuizReportService
{
    private static readonly Comparer<string> TurkishNameComparer =
        Comparer<string>.Create(QuizReportRules.CompareTurkishNames);

    private readonly IQuizReportRepository _repository;
    private readonly IAuditLogRepository _auditLog;
    private readonly IQuizReportWorkbook _workbook;
    private readonly TimeProvider _clock;

    public QuizReportService(
        IQuizReportRepository repository,
        IAuditLogRepository auditLog,
        IQuizReportWorkbook workbook,
        TimeProvider clock)
    {
        _repository = repository;
        _auditLog = auditLog;
        _workbook = workbook;
        _clock = clock;
    }

    public async Task<ServiceResult<QuizReportListView>> ListAsync(
        QuizLiveActor actor,
        CancellationToken cancellationToken)
    {
        if (!IsManager(actor))
        {
            return ServiceResult<QuizReportListView>.Failure(QuizReportErrors.Forbidden());
        }

        var rows = await _repository.ListEndedAsync(QuizReportRules.MaxSessions, cancellationToken);
        var sessions = rows
            .OrderByDescending(row => row.EndedAtUtc)
            .ThenByDescending(row => row.StartedAtUtc)
            .ThenBy(row => row.SessionId)
            .Select(row => new QuizReportSessionListItem(
                row.SessionId,
                row.StartedAtUtc,
                row.EndedAtUtc,
                row.QuestionCount,
                row.ParticipantCount,
                QuizReportRules.AverageCorrect(row.TotalCorrect, row.ParticipantCount)))
            .ToList();
        return ServiceResult<QuizReportListView>.Success(new QuizReportListView(sessions));
    }

    public async Task<ServiceResult<QuizReportDetailView>> GetDetailAsync(
        QuizLiveActor actor,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        if (!IsManager(actor))
        {
            return ServiceResult<QuizReportDetailView>.Failure(QuizReportErrors.Forbidden());
        }

        var detail = await BuildDetailAsync(sessionId, cancellationToken);
        if (!detail.Succeeded)
        {
            return detail;
        }

        var auditError = await AppendAuditAsync(
            actor.UserId,
            AuditLogEntry.QuizReportView,
            sessionId,
            cancellationToken);
        return auditError is null
            ? detail
            : ServiceResult<QuizReportDetailView>.Failure(auditError);
    }

    public async Task<ServiceResult<QuizReportExportFile>> ExportAsync(
        QuizLiveActor actor,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        if (!IsManager(actor))
        {
            return ServiceResult<QuizReportExportFile>.Failure(QuizReportErrors.Forbidden());
        }

        var detail = await BuildDetailAsync(sessionId, cancellationToken);
        if (!detail.Succeeded)
        {
            return ServiceResult<QuizReportExportFile>.Failure(detail.Error!);
        }

        var report = detail.Value!;
        var content = _workbook.Create(report);
        var auditError = await AppendAuditAsync(
            actor.UserId,
            AuditLogEntry.QuizReportExport,
            sessionId,
            cancellationToken);
        if (auditError is not null)
        {
            return ServiceResult<QuizReportExportFile>.Failure(auditError);
        }

        return ServiceResult<QuizReportExportFile>.Success(new QuizReportExportFile(
            content,
            QuizReportRules.ExportFileName(report.StartedAtUtc),
            QuizReportRules.ExcelContentType));
    }

    private async Task<ServiceResult<QuizReportDetailView>> BuildDetailAsync(
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        if (sessionId == Guid.Empty)
        {
            return ServiceResult<QuizReportDetailView>.Failure(QuizReportErrors.InvalidRequest());
        }

        var row = await _repository.FindEndedDetailAsync(sessionId, cancellationToken);
        if (row is null)
        {
            return ServiceResult<QuizReportDetailView>.Failure(QuizReportErrors.SessionNotFound());
        }

        var totalQuestions = row.Questions.Count;
        var participants = row.Participations
            .OrderBy(participation => participation.DisplayName, TurkishNameComparer)
            .ThenBy(participation => participation.JoinedAtUtc)
            .ThenBy(participation => participation.UserId)
            .Select(participation => new QuizReportParticipantView(
                participation.UserId,
                participation.DisplayName,
                row.Answers.Count(answer => answer.UserId == participation.UserId && answer.IsCorrect),
                totalQuestions,
                participation.JoinedAtUtc))
            .ToList();

        var questions = row.Questions
            .OrderBy(question => question.Order)
            .ThenBy(question => question.Id)
            .Select(question => new QuizReportQuestionView(
                question.Id,
                question.Order,
                question.Text,
                question.CorrectAnswerLetter,
                row.Answers.Count(answer => answer.QuestionId == question.Id && answer.IsCorrect),
                question.Options
                    .OrderBy(option => option.OptionIndex)
                    .Select(option => new QuizReportOptionView(
                        option.OptionIndex,
                        option.Text,
                        row.Answers.Count(answer =>
                            answer.QuestionId == question.Id
                            && answer.SelectedOptionIndex == option.OptionIndex)))
                    .ToList()))
            .ToList();

        var totalCorrect = participants.Sum(participant => participant.CorrectCount);
        var detail = new QuizReportDetailView(
            row.SessionId,
            row.StartedAtUtc,
            row.EndedAtUtc,
            totalQuestions,
            participants.Count,
            QuizReportRules.AverageCorrect(totalCorrect, participants.Count),
            participants,
            questions);
        return ServiceResult<QuizReportDetailView>.Success(detail);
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
                AuditLogEntry.QuizReportEntityType,
                sessionId,
                _clock.GetUtcNow().ToUniversalTime());
            await _auditLog.AppendAsync(entry, cancellationToken);
            return null;
        }
        catch (SignageConflictException)
        {
            return QuizReportErrors.OperationConflict();
        }
    }

    private static bool IsManager(QuizLiveActor actor) =>
        RolePermissions.Has(actor.Role, Permission.ManageQuiz);
}
