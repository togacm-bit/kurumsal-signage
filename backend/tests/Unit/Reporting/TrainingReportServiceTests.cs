using KurumsalSignage.Application.Audit.Abstractions;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Reporting;
using KurumsalSignage.Application.Reporting.Abstractions;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Application.Training;
using KurumsalSignage.Domain.Audit;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Training;

namespace KurumsalSignage.UnitTests.Reporting;

public sealed class TrainingReportServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Ended = Now.AddMinutes(10);

    private static readonly TrainingActor Admin = new(Guid.CreateVersion7(), "Sistem Yöneticisi", UserRole.Admin);
    private static readonly TrainingActor Specialist = new(Guid.CreateVersion7(), "İSG Sorumlusu", UserRole.SafetySpecialist);
    private static readonly TrainingActor Participant = new(Guid.CreateVersion7(), "Ayşe Yılmaz", UserRole.Participant);
    private static readonly TrainingActor Viewer = new(Guid.CreateVersion7(), "Ekran", UserRole.Viewer);

    private static (TrainingReportService Service, FakeTrainingReportRepository Repository, RecordingAuditLog Audit, FakeWorkbook Workbook)
        CreateService()
    {
        var repository = new FakeTrainingReportRepository();
        var audit = new RecordingAuditLog();
        var workbook = new FakeWorkbook();
        var service = new TrainingReportService(repository, audit, workbook, new FixedClock(Now));
        return (service, repository, audit, workbook);
    }

    private static TrainingReportDetailRow Row(
        Guid sessionId,
        IReadOnlyList<TrainingParticipation> participations,
        string title = "İSG eğitimi",
        string? description = null,
        IReadOnlyList<string>? equipmentIds = null) =>
        new(
            sessionId,
            title,
            description,
            equipmentIds ?? ["fire-extinguisher"],
            Now,
            Ended,
            participations);

    [Fact]
    public async Task List_RequiresManagerRole_AndReturnsSessionsNewestFirstWithLimit()
    {
        var (service, repository, audit, _) = CreateService();
        var older = Guid.CreateVersion7();
        var newer = Guid.CreateVersion7();
        var middle = Guid.CreateVersion7();
        repository.Summaries =
        [
            new TrainingReportSummaryRow(older, "Eski eğitim", Now.AddDays(-2), Now.AddDays(-2).AddMinutes(10), 3, 1200),
            new TrainingReportSummaryRow(newer, "Yeni eğitim", Now.AddDays(-1), Now.AddDays(-1).AddMinutes(10), 2, 600),
            new TrainingReportSummaryRow(middle, "Orta eğitim", Now.AddDays(-2), Now.AddDays(-2).AddMinutes(20), 0, 0)
        ];

        var adminResult = await service.ListAsync(Admin, CancellationToken.None);
        var specialistResult = await service.ListAsync(Specialist, CancellationToken.None);

        Assert.True(adminResult.Succeeded);
        Assert.True(specialistResult.Succeeded);
        Assert.Equal(100, repository.LastListLimit);
        Assert.Equal(100, TrainingReportRules.MaxSessions);
        Assert.Equal([newer, middle, older], adminResult.Value!.Sessions.Select(item => item.SessionId).ToArray());
        Assert.Equal("Yeni eğitim", adminResult.Value!.Sessions[0].Title);
        Assert.Equal(2, adminResult.Value!.Sessions[0].ParticipantCount);
        Assert.Equal(600, adminResult.Value!.Sessions[0].TotalDurationSeconds);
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
    public async Task Detail_ComposesSummaryParticipantsAndDuration()
    {
        var (service, repository, _, _) = CreateService();
        var sessionId = Guid.CreateVersion7();
        var ayse = TrainingParticipation.Create(
            sessionId, Guid.CreateVersion7(), "Ayşe Yılmaz", Now);
        ayse.Leave(Now.AddMinutes(5));
        var mehmet = TrainingParticipation.Create(
            sessionId, Guid.CreateVersion7(), "Mehmet Kaya", Now.AddSeconds(30));
        mehmet.Close(Ended);
        repository.Detail = Row(
            sessionId,
            [mehmet, ayse],
            title: "Yangın güvenliği",
            description: "Temel eğitim",
            equipmentIds: ["electrical-panel", "fire-extinguisher"]);

        var result = await service.GetDetailAsync(Admin, sessionId, CancellationToken.None);

        Assert.True(result.Succeeded);
        var detail = result.Value!;
        Assert.Equal(sessionId, detail.SessionId);
        Assert.Equal("Yangın güvenliği", detail.Title);
        Assert.Equal("Temel eğitim", detail.Description);
        Assert.Equal(["Yangın söndürücü", "Elektrik panosu"], detail.EquipmentNames);
        Assert.Equal(Now, detail.StartedAtUtc);
        Assert.Equal(Ended, detail.EndedAtUtc);
        Assert.Equal(2, detail.ParticipantCount);
        Assert.Equal(300, detail.Participants.Single(item => item.DisplayName == "Ayşe Yılmaz").DurationSeconds);
        Assert.Equal(
            Now.AddMinutes(5),
            detail.Participants.Single(item => item.DisplayName == "Ayşe Yılmaz").LeftAtUtc);
        Assert.Equal(570, detail.Participants.Single(item => item.DisplayName == "Mehmet Kaya").DurationSeconds);
        Assert.Null(detail.Participants.Single(item => item.DisplayName == "Mehmet Kaya").LeftAtUtc);
        Assert.Equal(870, detail.TotalDurationSeconds);
    }

    [Fact]
    public async Task Detail_SortsParticipantsByTurkishAlphabetThenJoinTime()
    {
        var (service, repository, _, _) = CreateService();
        var sessionId = Guid.CreateVersion7();
        var sameNameEarlier = TrainingParticipation.Create(
            sessionId, Guid.CreateVersion7(), "Ayşe Yılmaz", Now.AddSeconds(10));
        var sameNameLater = TrainingParticipation.Create(
            sessionId, Guid.CreateVersion7(), "Ayşe Yılmaz", Now.AddSeconds(20));
        var participations = new List<TrainingParticipation>
        {
            TrainingParticipation.Create(sessionId, Guid.CreateVersion7(), "Zeynep Kaya", Now.AddSeconds(1)),
            TrainingParticipation.Create(sessionId, Guid.CreateVersion7(), "Ümit Demir", Now.AddSeconds(2)),
            TrainingParticipation.Create(sessionId, Guid.CreateVersion7(), "Şule Arslan", Now.AddSeconds(3)),
            TrainingParticipation.Create(sessionId, Guid.CreateVersion7(), "Ömer Çelik", Now.AddSeconds(4)),
            TrainingParticipation.Create(sessionId, Guid.CreateVersion7(), "İbrahim Işık", Now.AddSeconds(5)),
            TrainingParticipation.Create(sessionId, Guid.CreateVersion7(), "Irmak Yıldız", Now.AddSeconds(6)),
            TrainingParticipation.Create(sessionId, Guid.CreateVersion7(), "Çetin Öz", Now.AddSeconds(7)),
            sameNameLater,
            TrainingParticipation.Create(sessionId, Guid.CreateVersion7(), "Ali Veli", Now.AddSeconds(8)),
            sameNameEarlier
        };
        repository.Detail = Row(sessionId, participations);

        var result = await service.GetDetailAsync(Admin, sessionId, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal(
            [
                "Ali Veli", "Ayşe Yılmaz", "Ayşe Yılmaz", "Çetin Öz", "Irmak Yıldız",
                "İbrahim Işık", "Ömer Çelik", "Şule Arslan", "Ümit Demir", "Zeynep Kaya"
            ],
            result.Value!.Participants.Select(item => item.DisplayName).ToArray());
        Assert.Equal(sameNameEarlier.UserId, result.Value!.Participants[1].UserId);
        Assert.Equal(sameNameLater.UserId, result.Value!.Participants[2].UserId);
    }

    [Fact]
    public async Task Detail_TreatsSessionEndedParticipationAsOpenUntilSessionEnd()
    {
        var (service, repository, _, _) = CreateService();
        var sessionId = Guid.CreateVersion7();
        var releaseTime = new DateTimeOffset(2026, 12, 18, 10, 10, 0, TimeSpan.Zero);
        var closedByEnd = TrainingParticipation.Create(
            sessionId, Guid.CreateVersion7(), "Aylin Sonu", Now.AddMilliseconds(500));
        closedByEnd.Close(releaseTime);
        var openWithoutClose = TrainingParticipation.Create(
            sessionId, Guid.CreateVersion7(), "Berk Açık", Now.AddMinutes(9));
        var leftEarly = TrainingParticipation.Create(
            sessionId, Guid.CreateVersion7(), "Ceren Erken", Now);
        leftEarly.Leave(Now.AddMilliseconds(2750));
        var zero = TrainingParticipation.Create(
            sessionId, Guid.CreateVersion7(), "Deniz Sıfır", releaseTime);
        zero.Leave(releaseTime);
        repository.Detail = Row(sessionId, [closedByEnd, openWithoutClose, leftEarly, zero]);

        var result = await service.GetDetailAsync(Admin, sessionId, CancellationToken.None);

        Assert.True(result.Succeeded);
        var detail = result.Value!;
        var aylin = detail.Participants.Single(item => item.DisplayName == "Aylin Sonu");
        Assert.Null(aylin.LeftAtUtc);
        Assert.Equal(599, aylin.DurationSeconds);
        var berk = detail.Participants.Single(item => item.DisplayName == "Berk Açık");
        Assert.Null(berk.LeftAtUtc);
        Assert.Equal(60, berk.DurationSeconds);
        var ceren = detail.Participants.Single(item => item.DisplayName == "Ceren Erken");
        Assert.Equal(Now.AddMilliseconds(2750), ceren.LeftAtUtc);
        Assert.Equal(2, ceren.DurationSeconds);
        var deniz = detail.Participants.Single(item => item.DisplayName == "Deniz Sıfır");
        Assert.Null(deniz.LeftAtUtc);
        Assert.Equal(0, deniz.DurationSeconds);
        Assert.Equal(661, detail.TotalDurationSeconds);

        Assert.Equal("0 dk 0 sn", TrainingReportRules.FormatDuration(0));
        Assert.Equal("0 dk 59 sn", TrainingReportRules.FormatDuration(59));
        Assert.Equal("11 dk 1 sn", TrainingReportRules.FormatDuration(661));
        Assert.Equal("120 dk 5 sn", TrainingReportRules.FormatDuration(7205));
        Assert.Equal("0 dk 0 sn", TrainingReportRules.FormatDuration(-5));
    }

    [Fact]
    public async Task Export_BuildsFileNameAndWorkbook_AndAuditsExport()
    {
        var (service, repository, audit, workbook) = CreateService();
        var sessionId = Guid.CreateVersion7();
        repository.Detail = Row(sessionId, []);

        var result = await service.ExportAsync(Admin, sessionId, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal(new byte[] { 1, 2, 3 }, result.Value!.Content);
        Assert.Equal("egitim-raporu-20261218-1300.xlsx", result.Value!.FileName);
        Assert.Equal(QuizReportRules.ExcelContentType, result.Value!.ContentType);
        Assert.Equal(1, workbook.Calls);
        Assert.Equal(sessionId, workbook.LastReport!.SessionId);
        Assert.Single(audit.Entries);
        Assert.Equal(AuditLogEntry.TrainingReportExport, audit.Entries[0].Action);
        Assert.Equal("training_report_export", audit.Entries[0].Action);
        Assert.Equal("TrainingSession", audit.Entries[0].EntityType);
        Assert.Equal(Admin.UserId, audit.Entries[0].ActorUserId);
        Assert.Equal(sessionId, audit.Entries[0].EntityId);
        Assert.Equal(Now, audit.Entries[0].OccurredAtUtc);
    }

    [Fact]
    public async Task AuditLog_IsWrittenForDetailViewAndExport_NotForList()
    {
        var (service, repository, audit, _) = CreateService();
        var sessionId = Guid.CreateVersion7();
        repository.Detail = Row(sessionId, []);
        repository.Summaries = [];

        await service.ListAsync(Admin, CancellationToken.None);
        Assert.Empty(audit.Entries);

        var detail = await service.GetDetailAsync(Admin, sessionId, CancellationToken.None);
        Assert.True(detail.Succeeded);
        Assert.Single(audit.Entries);
        Assert.Equal(AuditLogEntry.TrainingReportView, audit.Entries[0].Action);
        Assert.Equal("training_report_view", audit.Entries[0].Action);

        var export = await service.ExportAsync(Admin, sessionId, CancellationToken.None);
        Assert.True(export.Succeeded);
        Assert.Equal(2, audit.Entries.Count);
        Assert.Equal(AuditLogEntry.TrainingReportExport, audit.Entries[1].Action);
        Assert.Equal(Admin.UserId, audit.Entries[1].ActorUserId);

        var failingAudit = new RecordingAuditLog { ThrowConflict = true };
        var failingService = new TrainingReportService(
            repository, failingAudit, new FakeWorkbook(), new FixedClock(Now));
        var failedDetail = await failingService.GetDetailAsync(Admin, sessionId, CancellationToken.None);
        Assert.False(failedDetail.Succeeded);
        Assert.Equal("operation_conflict", failedDetail.Error!.Code);
        var failedExport = await failingService.ExportAsync(Admin, sessionId, CancellationToken.None);
        Assert.False(failedExport.Succeeded);
        Assert.Equal("operation_conflict", failedExport.Error!.Code);
    }

    [Fact]
    public async Task DetailAndExport_ReturnTurkishNotFoundForMissingOrActiveSession_AndInvalidRequest()
    {
        var (service, repository, audit, workbook) = CreateService();
        repository.Detail = null;

        foreach (var call in new Func<Guid, Task<ServiceResult<TrainingReportDetailView?>>>[]
                 {
                     id => WrapDetail(service.GetDetailAsync(Admin, id, CancellationToken.None)),
                     id => WrapExport(service.ExportAsync(Admin, id, CancellationToken.None))
                 })
        {
            var invalid = await call(Guid.Empty);
            Assert.Equal("training_report_invalid_request", invalid.Error!.Code);
            Assert.Equal("Geçersiz istek.", invalid.Error.Message);

            var missing = await call(Guid.CreateVersion7());
            Assert.Equal("training_report_not_found", missing.Error!.Code);
            Assert.Equal("Eğitim bulunamadı.", missing.Error.Message);
        }

        Assert.Empty(audit.Entries);
        Assert.Equal(0, workbook.Calls);
        Assert.Equal(2, repository.DetailCalls);
    }

    private static async Task<ServiceResult<TrainingReportDetailView?>> WrapDetail(
        Task<ServiceResult<TrainingReportDetailView>> task)
    {
        var result = await task;
        return result.Succeeded
            ? new ServiceResult<TrainingReportDetailView?>(true, result.Value, null)
            : new ServiceResult<TrainingReportDetailView?>(false, null, result.Error);
    }

    private static async Task<ServiceResult<TrainingReportDetailView?>> WrapExport(
        Task<ServiceResult<TrainingReportExportFile>> task)
    {
        var result = await task;
        return result.Succeeded
            ? new ServiceResult<TrainingReportDetailView?>(true, null, null)
            : new ServiceResult<TrainingReportDetailView?>(false, null, result.Error);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeTrainingReportRepository : ITrainingReportRepository
    {
        public IReadOnlyList<TrainingReportSummaryRow> Summaries { get; set; } = [];

        public TrainingReportDetailRow? Detail { get; set; }

        public int LastListLimit { get; private set; }

        public int ListCalls { get; private set; }

        public int DetailCalls { get; private set; }

        public Task<IReadOnlyList<TrainingReportSummaryRow>> ListEndedAsync(
            int limit,
            CancellationToken cancellationToken)
        {
            ListCalls++;
            LastListLimit = limit;
            return Task.FromResult(Summaries);
        }

        public Task<TrainingReportDetailRow?> FindEndedDetailAsync(
            Guid sessionId,
            CancellationToken cancellationToken)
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

    private sealed class FakeWorkbook : ITrainingReportWorkbook
    {
        public int Calls { get; private set; }

        public TrainingReportDetailView? LastReport { get; private set; }

        public byte[] Create(TrainingReportDetailView report)
        {
            Calls++;
            LastReport = report;
            return [1, 2, 3];
        }
    }
}
