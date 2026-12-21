using KurumsalSignage.Application.Audit.Abstractions;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Quiz;
using KurumsalSignage.Application.Reporting;
using KurumsalSignage.Application.Reporting.Abstractions;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Domain.Audit;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Quiz;

namespace KurumsalSignage.UnitTests.Reporting;

public sealed class QuizReportServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    private static readonly QuizLiveActor Admin = new(Guid.CreateVersion7(), "Sistem Yöneticisi", UserRole.Admin);
    private static readonly QuizLiveActor Specialist = new(Guid.CreateVersion7(), "İSG Sorumlusu", UserRole.SafetySpecialist);
    private static readonly QuizLiveActor Participant = new(Guid.CreateVersion7(), "Ayşe Yılmaz", UserRole.Participant);
    private static readonly QuizLiveActor Viewer = new(Guid.CreateVersion7(), "Ekran", UserRole.Viewer);

    private static (QuizReportService Service, FakeQuizReportRepository Repository, RecordingAuditLog Audit, FakeWorkbook Workbook)
        CreateService()
    {
        var repository = new FakeQuizReportRepository();
        var audit = new RecordingAuditLog();
        var workbook = new FakeWorkbook();
        var service = new QuizReportService(repository, audit, workbook, new FixedClock(Now));
        return (service, repository, audit, workbook);
    }

    private static QuizLiveSession EndedSession(
        DateTimeOffset startedAtUtc,
        DateTimeOffset endedAtUtc,
        params (string Text, string[] Options, int CorrectIndex, int Duration)[] snapshots)
    {
        var list = snapshots.Length == 0
            ? [("Soru 1", new[] { "Birinci", "İkinci", "Üçüncü" }, 1, 20)]
            : snapshots;
        var session = QuizLiveSession.Start(
            list.Select(snapshot => new QuizLiveQuestionSnapshot(
                Guid.CreateVersion7(),
                snapshot.Text,
                snapshot.Options,
                snapshot.CorrectIndex,
                snapshot.Duration)),
            startedAtUtc);
        session.End(endedAtUtc);
        return session;
    }

    private static QuizReportDetailRow DetailRow(
        QuizLiveSession session,
        IReadOnlyList<QuizLiveParticipation> participations,
        IReadOnlyList<QuizLiveAnswer> answers) =>
        new(
            session.Id,
            session.StartedAtUtc,
            session.EndedAtUtc!.Value,
            session.Questions,
            participations,
            answers);

    [Fact]
    public async Task List_RequiresManagerRole_AndReturnsSessionsNewestFirstWithLimit()
    {
        var (service, repository, audit, _) = CreateService();
        var older = Guid.CreateVersion7();
        var newer = Guid.CreateVersion7();
        var middle = Guid.CreateVersion7();
        repository.Summaries =
        [
            new QuizReportSummaryRow(older, Now.AddDays(-2), Now.AddDays(-2).AddMinutes(10), 3, 4, 6),
            new QuizReportSummaryRow(newer, Now.AddDays(-1), Now.AddDays(-1).AddMinutes(10), 2, 2, 5),
            new QuizReportSummaryRow(middle, Now.AddDays(-2), Now.AddDays(-2).AddMinutes(20), 1, 0, 0)
        ];

        var adminResult = await service.ListAsync(Admin, CancellationToken.None);
        var specialistResult = await service.ListAsync(Specialist, CancellationToken.None);

        Assert.True(adminResult.Succeeded);
        Assert.True(specialistResult.Succeeded);
        Assert.Equal(QuizReportRules.MaxSessions, repository.LastListLimit);
        Assert.Equal(100, repository.LastListLimit);
        Assert.Equal([newer, middle, older], adminResult.Value!.Sessions.Select(item => item.SessionId).ToArray());
        Assert.Equal(2.50m, adminResult.Value!.Sessions[0].AverageCorrect);
        Assert.Null(adminResult.Value!.Sessions[1].AverageCorrect);
        Assert.Equal(1.50m, adminResult.Value!.Sessions[2].AverageCorrect);
        Assert.Equal(3, adminResult.Value!.Sessions[2].QuestionCount);
        Assert.Equal(4, adminResult.Value!.Sessions[2].ParticipantCount);
        Assert.Empty(audit.Entries);

        repository.Summaries = [];
        var empty = await service.ListAsync(Admin, CancellationToken.None);
        Assert.True(empty.Succeeded);
        Assert.Empty(empty.Value!.Sessions);
    }

    [Fact]
    public async Task RoleGates_RejectNonManagersForListDetailAndExport()
    {
        var (service, repository, audit, workbook) = CreateService();
        var sessionId = Guid.CreateVersion7();

        foreach (var actor in new[] { Participant, Viewer })
        {
            var list = await service.ListAsync(actor, CancellationToken.None);
            Assert.False(list.Succeeded);
            Assert.Equal("forbidden", list.Error!.Code);
            Assert.Equal("Bu işlem için yetkiniz yok.", list.Error.Message);

            var detail = await service.GetDetailAsync(actor, sessionId, CancellationToken.None);
            Assert.False(detail.Succeeded);
            Assert.Equal("forbidden", detail.Error!.Code);

            var export = await service.ExportAsync(actor, sessionId, CancellationToken.None);
            Assert.False(export.Succeeded);
            Assert.Equal("forbidden", export.Error!.Code);
        }

        Assert.Equal(0, repository.ListCalls);
        Assert.Equal(0, repository.DetailCalls);
        Assert.Empty(audit.Entries);
        Assert.Equal(0, workbook.Calls);
    }

    [Fact]
    public async Task Detail_SortsParticipantsByTurkishAlphabetThenJoinTime()
    {
        var (service, repository, _, _) = CreateService();
        var session = EndedSession(Now, Now.AddMinutes(5));
        var sameNameEarlier = QuizLiveParticipation.Create(session.Id, Guid.CreateVersion7(), "Ayşe Yılmaz", Now.AddSeconds(10));
        var sameNameLater = QuizLiveParticipation.Create(session.Id, Guid.CreateVersion7(), "Ayşe Yılmaz", Now.AddSeconds(20));
        var participations = new List<QuizLiveParticipation>
        {
            QuizLiveParticipation.Create(session.Id, Guid.CreateVersion7(), "Zeynep Kaya", Now.AddSeconds(1)),
            QuizLiveParticipation.Create(session.Id, Guid.CreateVersion7(), "Ümit Demir", Now.AddSeconds(2)),
            QuizLiveParticipation.Create(session.Id, Guid.CreateVersion7(), "Şule Arslan", Now.AddSeconds(3)),
            QuizLiveParticipation.Create(session.Id, Guid.CreateVersion7(), "Ömer Çelik", Now.AddSeconds(4)),
            QuizLiveParticipation.Create(session.Id, Guid.CreateVersion7(), "İbrahim Işık", Now.AddSeconds(5)),
            QuizLiveParticipation.Create(session.Id, Guid.CreateVersion7(), "Irmak Yıldız", Now.AddSeconds(6)),
            QuizLiveParticipation.Create(session.Id, Guid.CreateVersion7(), "Çetin Öz", Now.AddSeconds(7)),
            sameNameLater,
            QuizLiveParticipation.Create(session.Id, Guid.CreateVersion7(), "Ali Veli", Now.AddSeconds(8)),
            sameNameEarlier
        };
        repository.Detail = DetailRow(session, participations, []);

        var result = await service.GetDetailAsync(Admin, session.Id, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal(
            [
                "Ali Veli", "Ayşe Yılmaz", "Ayşe Yılmaz", "Çetin Öz", "Irmak Yıldız",
                "İbrahim Işık", "Ömer Çelik", "Şule Arslan", "Ümit Demir", "Zeynep Kaya"
            ],
            result.Value!.Participants.Select(item => item.DisplayName).ToArray());
        Assert.Equal(sameNameEarlier.UserId, result.Value!.Participants[1].UserId);
        Assert.Equal(sameNameLater.UserId, result.Value!.Participants[2].UserId);
        Assert.Equal(session.Questions.Count, result.Value!.Participants[0].TotalQuestions);
    }

    [Fact]
    public async Task Detail_ComposesSummaryParticipantsAndQuestionDistribution()
    {
        var (service, repository, _, _) = CreateService();
        var session = EndedSession(
            Now,
            Now.AddMinutes(2),
            ("Birinci soru", ["Birinci", "İkinci", "Üçüncü"], 1, 20),
            ("İkinci soru", ["Doğru", "Yanlış"], 0, 25));
        var firstQuestion = session.Questions.OrderBy(question => question.Order).First();
        var secondQuestion = session.Questions.OrderBy(question => question.Order).Last();
        var ayse = QuizLiveParticipation.Create(session.Id, Guid.CreateVersion7(), "Ayşe Yılmaz", Now.AddSeconds(5));
        var mehmet = QuizLiveParticipation.Create(session.Id, Guid.CreateVersion7(), "Mehmet Kaya", Now.AddSeconds(6));
        var zeynep = QuizLiveParticipation.Create(session.Id, Guid.CreateVersion7(), "Zeynep Demir", Now.AddSeconds(7));
        var answers = new List<QuizLiveAnswer>
        {
            QuizLiveAnswer.Create(firstQuestion, ayse.UserId, 1, Now.AddSeconds(10)),
            QuizLiveAnswer.Create(secondQuestion, ayse.UserId, 1, Now.AddSeconds(30)),
            QuizLiveAnswer.Create(firstQuestion, mehmet.UserId, 1, Now.AddSeconds(11))
        };
        repository.Detail = DetailRow(session, [zeynep, mehmet, ayse], answers);

        var result = await service.GetDetailAsync(Admin, session.Id, CancellationToken.None);

        Assert.True(result.Succeeded);
        var detail = result.Value!;
        Assert.Equal(session.Id, detail.SessionId);
        Assert.Equal(2, detail.QuestionCount);
        Assert.Equal(3, detail.ParticipantCount);
        Assert.Equal(0.67m, detail.AverageCorrect);

        Assert.Equal(["Ayşe Yılmaz", "Mehmet Kaya", "Zeynep Demir"], detail.Participants.Select(item => item.DisplayName).ToArray());
        Assert.Equal(1, detail.Participants[0].CorrectCount);
        Assert.Equal(2, detail.Participants[0].TotalQuestions);
        Assert.Equal(1, detail.Participants[1].CorrectCount);
        Assert.Equal(0, detail.Participants[2].CorrectCount);
        Assert.Equal(2, detail.Participants[2].TotalQuestions);

        Assert.Equal(2, detail.Questions.Count);
        Assert.Equal(1, detail.Questions[0].Order);
        Assert.Equal("Birinci soru", detail.Questions[0].Text);
        Assert.Equal("B", detail.Questions[0].CorrectAnswer);
        Assert.Equal(2, detail.Questions[0].CorrectAnswerCount);
        Assert.Equal([0, 2, 0], detail.Questions[0].Options.Select(option => option.AnswerCount).ToArray());
        Assert.Equal(["Birinci", "İkinci", "Üçüncü"], detail.Questions[0].Options.Select(option => option.Text).ToArray());
        Assert.Equal(2, detail.Questions[1].Order);
        Assert.Equal("A", detail.Questions[1].CorrectAnswer);
        Assert.Equal(0, detail.Questions[1].CorrectAnswerCount);
        Assert.Equal([0, 1], detail.Questions[1].Options.Select(option => option.AnswerCount).ToArray());
    }

    [Fact]
    public async Task Export_BuildsFileNameAndWorkbook_AndAuditsExport()
    {
        var (service, repository, audit, workbook) = CreateService();
        var session = EndedSession(Now, Now.AddMinutes(5));
        repository.Detail = DetailRow(session, [], []);

        var result = await service.ExportAsync(Admin, session.Id, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal(new byte[] { 1, 2, 3 }, result.Value!.Content);
        Assert.Equal("sinav-raporu-20261218-1300.xlsx", result.Value!.FileName);
        Assert.Equal(QuizReportRules.ExcelContentType, result.Value!.ContentType);
        Assert.Equal(1, workbook.Calls);
        Assert.Equal(session.Id, workbook.LastReport!.SessionId);
        Assert.Single(audit.Entries);
        Assert.Equal(AuditLogEntry.QuizReportExport, audit.Entries[0].Action);
        Assert.Equal(Admin.UserId, audit.Entries[0].ActorUserId);
        Assert.Equal(session.Id, audit.Entries[0].EntityId);
        Assert.Equal(AuditLogEntry.QuizReportEntityType, audit.Entries[0].EntityType);
        Assert.Equal(Now, audit.Entries[0].OccurredAtUtc);
    }

    [Fact]
    public async Task AuditLog_IsWrittenForDetailViewAndExport_NotForList()
    {
        var (service, repository, audit, _) = CreateService();
        var session = EndedSession(Now, Now.AddMinutes(5));
        repository.Detail = DetailRow(session, [], []);
        repository.Summaries = [];

        await service.ListAsync(Admin, CancellationToken.None);
        Assert.Empty(audit.Entries);

        var detail = await service.GetDetailAsync(Admin, session.Id, CancellationToken.None);
        Assert.True(detail.Succeeded);
        Assert.Single(audit.Entries);
        Assert.Equal(AuditLogEntry.QuizReportView, audit.Entries[0].Action);

        var export = await service.ExportAsync(Admin, session.Id, CancellationToken.None);
        Assert.True(export.Succeeded);
        Assert.Equal(2, audit.Entries.Count);
        Assert.Equal(AuditLogEntry.QuizReportExport, audit.Entries[1].Action);
        Assert.Equal(Admin.UserId, audit.Entries[1].ActorUserId);

        // Export ayrıca görüntüleme kaydı yazmaz; audit hatası sonuç döndürmez (fail-closed).
        var failingAudit = new RecordingAuditLog { ThrowConflict = true };
        var failingService = new QuizReportService(repository, failingAudit, new FakeWorkbook(), new FixedClock(Now));
        var failedDetail = await failingService.GetDetailAsync(Admin, session.Id, CancellationToken.None);
        Assert.False(failedDetail.Succeeded);
        Assert.Equal("operation_conflict", failedDetail.Error!.Code);
        var failedExport = await failingService.ExportAsync(Admin, session.Id, CancellationToken.None);
        Assert.False(failedExport.Succeeded);
        Assert.Equal("operation_conflict", failedExport.Error!.Code);
    }

    [Fact]
    public async Task DetailAndExport_ReturnTurkishNotFoundForMissingOrActiveSession_AndInvalidRequest()
    {
        var (service, repository, audit, workbook) = CreateService();
        repository.Detail = null;

        foreach (var call in new Func<Guid, Task<ServiceResult<QuizReportDetailView?>>>[]
                 {
                     id => WrapDetail(service.GetDetailAsync(Admin, id, CancellationToken.None)),
                     id => WrapExport(service.ExportAsync(Admin, id, CancellationToken.None))
                 })
        {
            var invalid = await call(Guid.Empty);
            Assert.Equal("quiz_report_invalid_request", invalid.Error!.Code);
            Assert.Equal("Geçersiz istek.", invalid.Error.Message);

            var missing = await call(Guid.CreateVersion7());
            Assert.Equal("quiz_report_not_found", missing.Error!.Code);
            Assert.Equal("Sınav bulunamadı.", missing.Error.Message);
        }

        Assert.Empty(audit.Entries);
        Assert.Equal(0, workbook.Calls);
        Assert.Equal(2, repository.DetailCalls);
    }

    private static async Task<ServiceResult<QuizReportDetailView?>> WrapDetail(Task<ServiceResult<QuizReportDetailView>> task)
    {
        var result = await task;
        return result.Succeeded
            ? new ServiceResult<QuizReportDetailView?>(true, result.Value, null)
            : new ServiceResult<QuizReportDetailView?>(false, null, result.Error);
    }

    private static async Task<ServiceResult<QuizReportDetailView?>> WrapExport(Task<ServiceResult<QuizReportExportFile>> task)
    {
        var result = await task;
        return result.Succeeded
            ? new ServiceResult<QuizReportDetailView?>(true, null, null)
            : new ServiceResult<QuizReportDetailView?>(false, null, result.Error);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeQuizReportRepository : IQuizReportRepository
    {
        public IReadOnlyList<QuizReportSummaryRow> Summaries { get; set; } = [];

        public QuizReportDetailRow? Detail { get; set; }

        public int LastListLimit { get; private set; }

        public int ListCalls { get; private set; }

        public int DetailCalls { get; private set; }

        public Task<IReadOnlyList<QuizReportSummaryRow>> ListEndedAsync(int limit, CancellationToken cancellationToken)
        {
            ListCalls++;
            LastListLimit = limit;
            return Task.FromResult(Summaries);
        }

        public Task<QuizReportDetailRow?> FindEndedDetailAsync(Guid sessionId, CancellationToken cancellationToken)
        {
            DetailCalls++;
            return Task.FromResult(Detail is { } row && row.SessionId == sessionId ? row : null);
        }
    }

    private sealed class RecordingAuditLog : IAuditLogRepository
    {
        public List<AuditLogEntry> Entries { get; } = [];

        public bool ThrowConflict { get; set; }

        public Task AppendAsync(AuditLogEntry entry, CancellationToken cancellationToken)
        {
            if (ThrowConflict)
            {
                throw new SignageConflictException("Denetim kaydı çakıştı.", new InvalidOperationException());
            }

            Entries.Add(entry);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<AuditLogEntry>> ListAsync(
            string? action,
            string? entityType,
            DateTimeOffset? fromUtc,
            DateTimeOffset? toUtcExclusive,
            int offset,
            int limit,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AuditLogEntry>>([]);

        public Task<int> CountAsync(
            string? action,
            string? entityType,
            DateTimeOffset? fromUtc,
            DateTimeOffset? toUtcExclusive,
            CancellationToken cancellationToken) =>
            Task.FromResult(0);
    }

    private sealed class FakeWorkbook : IQuizReportWorkbook
    {
        public int Calls { get; private set; }

        public QuizReportDetailView? LastReport { get; private set; }

        public byte[] Create(QuizReportDetailView report)
        {
            Calls++;
            LastReport = report;
            return [1, 2, 3];
        }
    }
}
