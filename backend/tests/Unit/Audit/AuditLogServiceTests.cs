using KurumsalSignage.Application.Audit;
using KurumsalSignage.Application.Audit.Abstractions;
using KurumsalSignage.Application.Identity.Abstractions;
using KurumsalSignage.Domain.Audit;
using KurumsalSignage.Domain.Identity;

namespace KurumsalSignage.UnitTests.Audit;

public sealed class AuditLogServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);

    private static User NewUser(string username, string displayName, UserRole role, bool active = true)
    {
        var user = User.Create(Guid.NewGuid(), username, displayName, "hash", role, false, Now);
        if (!active)
        {
            user.Deactivate();
        }

        return user;
    }

    private static AuditLogEntry Entry(
        Guid actorId,
        string action,
        string entityType,
        DateTimeOffset? at = null) =>
        AuditLogEntry.Create(actorId, action, entityType, Guid.NewGuid(), at ?? Now);

    private static (AuditLogService Service, FakeAuditLogRepository Audit, FakeUserRepository Users) Create(
        params User[] users)
    {
        var audit = new FakeAuditLogRepository();
        var userRepo = new FakeUserRepository(users);
        return (new AuditLogService(audit, userRepo), audit, userRepo);
    }

    [Fact]
    public async Task ListAsync_MapsLabelsActorAndRawCodes()
    {
        var admin = NewUser("admin", "Sistem Yöneticisi", UserRole.Admin);
        var (service, audit, _) = Create(admin);
        var unknown = Entry(Guid.NewGuid(), "custom_action", "CustomEntity");
        // Bilinen kayıt daha yeni: sıralama zaman azalan olduğundan Guid sırasından bağımsızdır.
        var known = Entry(admin.Id, AuditLogEntry.QuizReportView, AuditLogEntry.QuizReportEntityType, Now.AddMinutes(1));
        audit.Entries.Add(unknown);
        audit.Entries.Add(known);

        var result = await service.ListAsync(UserRole.Admin, null, null, null, null, 1, CancellationToken.None);

        Assert.True(result.Succeeded);
        var page = result.Value!;
        Assert.Equal(1, page.Page);
        Assert.Equal(50, page.PageSize);
        Assert.Equal(2, page.TotalCount);
        Assert.Equal(2, page.Items.Count);

        var first = page.Items[0];
        Assert.Equal(known.Id, first.Id);
        Assert.Equal("Sınav raporu görüntüleme", first.ActionLabel);
        Assert.Equal("Sınav raporu görüntüleme", page.Items[0].ActionLabel);
        Assert.Equal("quiz_report_view", first.Action);
        Assert.Equal("Canlı Sınav", first.EntityTypeLabel);
        Assert.Equal("QuizLiveSession", first.EntityType);
        Assert.Equal("admin", first.ActorUsername);
        Assert.Equal("Sistem Yöneticisi", first.ActorDisplayName);
        Assert.Equal(admin.Id, first.ActorUserId);

        // Bilinmeyen kodlar ham haliyle döner; kullanıcı bulunamazsa aktör adı null'dır.
        var second = page.Items[1];
        Assert.Equal("custom_action", second.Action);
        Assert.Equal("custom_action", second.ActionLabel);
        Assert.Equal("CustomEntity", second.EntityType);
        Assert.Equal("CustomEntity", second.EntityTypeLabel);
        Assert.Null(second.ActorUsername);
        Assert.Null(second.ActorDisplayName);
        Assert.Equal(unknown.ActorUserId, second.ActorUserId);
        Assert.Equal(unknown.EntityId, second.EntityId);
    }

    [Fact]
    public async Task ListAsync_ConvertsIstanbulDayBoundsAndValidatesFilters()
    {
        var admin = NewUser("admin", "Sistem Yöneticisi", UserRole.Admin);
        var (service, audit, _) = Create(admin);
        // 2026-12-21 İstanbul günü = [2026-12-20T21:00Z, 2026-12-21T21:00Z).
        audit.Entries.Add(Entry(admin.Id, AuditLogEntry.QuizReportView, AuditLogEntry.QuizReportEntityType,
            new DateTimeOffset(2026, 12, 20, 20, 59, 59, TimeSpan.Zero)));
        audit.Entries.Add(Entry(admin.Id, AuditLogEntry.QuizReportView, AuditLogEntry.QuizReportEntityType,
            new DateTimeOffset(2026, 12, 20, 21, 0, 0, TimeSpan.Zero)));
        audit.Entries.Add(Entry(admin.Id, AuditLogEntry.TrainingReportView, AuditLogEntry.TrainingReportEntityType,
            new DateTimeOffset(2026, 12, 21, 20, 59, 59, TimeSpan.Zero)));
        audit.Entries.Add(Entry(admin.Id, AuditLogEntry.QuizReportView, AuditLogEntry.QuizReportEntityType,
            new DateTimeOffset(2026, 12, 21, 21, 0, 0, TimeSpan.Zero)));

        var day = new DateOnly(2026, 12, 21);
        var result = await service.ListAsync(
            UserRole.Admin,
            AuditLogEntry.QuizReportView,
            AuditLogEntry.QuizReportEntityType,
            day,
            day,
            1,
            CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 21, 0, 0, TimeSpan.Zero), audit.LastFromUtc);
        Assert.Equal(new DateTimeOffset(2026, 12, 21, 21, 0, 0, TimeSpan.Zero), audit.LastToExclusiveUtc);
        Assert.Equal(AuditLogEntry.QuizReportView, audit.LastAction);
        Assert.Equal(AuditLogEntry.QuizReportEntityType, audit.LastEntityType);
        var item = Assert.Single(result.Value!.Items);
        Assert.Equal(
            new DateTimeOffset(2026, 12, 20, 21, 0, 0, TimeSpan.Zero),
            item.OccurredAtUtc);
        Assert.Equal(1, result.Value.TotalCount);
    }

    [Fact]
    public async Task ListAsync_RejectsInvalidFilterPageAndDateRange()
    {
        var admin = NewUser("admin", "Sistem Yöneticisi", UserRole.Admin);
        var (service, audit, _) = Create(admin);

        var forbidden = await service.ListAsync(UserRole.SafetySpecialist, null, null, null, null, 1, CancellationToken.None);
        Assert.Equal("forbidden", forbidden.Error!.Code);

        var pageZero = await service.ListAsync(UserRole.Admin, null, null, null, null, 0, CancellationToken.None);
        Assert.Equal("invalid_page", pageZero.Error!.Code);

        var badAction = await service.ListAsync(UserRole.Admin, "not_an_action", null, null, null, 1, CancellationToken.None);
        Assert.Equal("invalid_filter", badAction.Error!.Code);

        var badEntity = await service.ListAsync(UserRole.Admin, null, "NotAnEntity", null, null, 1, CancellationToken.None);
        Assert.Equal("invalid_filter", badEntity.Error!.Code);

        var reversed = await service.ListAsync(
            UserRole.Admin, null, null, new DateOnly(2026, 12, 22), new DateOnly(2026, 12, 21), 1, CancellationToken.None);
        Assert.Equal("invalid_date_range", reversed.Error!.Code);

        var minDate = await service.ListAsync(
            UserRole.Admin, null, null, DateOnly.MinValue, null, 1, CancellationToken.None);
        Assert.Equal("invalid_date", minDate.Error!.Code);

        var maxDate = await service.ListAsync(
            UserRole.Admin, null, null, null, DateOnly.MaxValue, 1, CancellationToken.None);
        Assert.Equal("invalid_date", maxDate.Error!.Code);

        Assert.Equal(0, audit.CountCalls);
        Assert.Equal(0, audit.ListCalls);
        Assert.Equal(0, audit.AppendCalls);
    }

    [Fact]
    public async Task ListAsync_HandlesDeactivatedAndMissingActorUsers()
    {
        var admin = NewUser("admin", "Sistem Yöneticisi", UserRole.Admin);
        var inactive = NewUser("eski", "Eski Kullanıcı", UserRole.SafetySpecialist, active: false);
        var (service, audit, _) = Create(admin, inactive);
        audit.Entries.Add(Entry(inactive.Id, AuditLogEntry.TrainingReportExport, AuditLogEntry.TrainingReportEntityType));
        audit.Entries.Add(Entry(Guid.NewGuid(), AuditLogEntry.TrainingReportView, AuditLogEntry.TrainingReportEntityType));

        var result = await service.ListAsync(UserRole.Admin, null, null, null, null, 1, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal(2, result.Value!.Items.Count);
        var deactivated = result.Value.Items.Single(item => item.ActorUserId == inactive.Id);
        Assert.Equal("eski", deactivated.ActorUsername);
        Assert.Equal("Eski Kullanıcı", deactivated.ActorDisplayName);
        Assert.Equal("Eğitim raporu dışa aktarma", deactivated.ActionLabel);
        Assert.Equal("Eğitim Oturumu", deactivated.EntityTypeLabel);

        var missing = result.Value.Items.Single(item => item.ActorUserId != inactive.Id);
        Assert.Null(missing.ActorUsername);
        Assert.Null(missing.ActorDisplayName);
    }

    [Fact]
    public async Task ListAsync_IsReadOnlyAndWritesNothing()
    {
        var admin = NewUser("admin", "Sistem Yöneticisi", UserRole.Admin);
        var (service, audit, users) = Create(admin);
        audit.Entries.Add(Entry(admin.Id, AuditLogEntry.QuizReportExport, AuditLogEntry.QuizReportEntityType));

        var result = await service.ListAsync(UserRole.Admin, null, null, null, null, 1, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal(0, audit.AppendCalls);
        Assert.Equal(1, audit.CountCalls);
        Assert.Equal(1, audit.ListCalls);
        Assert.Equal(1, users.ListCalls);
        Assert.Single(audit.Entries);
    }

    [Fact]
    public async Task ListAsync_OutOfRangePageReturnsEmptyWithTotalWithoutListQuery()
    {
        var admin = NewUser("admin", "Sistem Yöneticisi", UserRole.Admin);
        var (service, audit, _) = Create(admin);
        audit.Entries.Add(Entry(admin.Id, AuditLogEntry.QuizReportView, AuditLogEntry.QuizReportEntityType));

        var result = await service.ListAsync(UserRole.Admin, null, null, null, null, 2, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Empty(result.Value!.Items);
        Assert.Equal(2, result.Value.Page);
        Assert.Equal(1, result.Value.TotalCount);
        Assert.Equal(1, audit.CountCalls);
        Assert.Equal(0, audit.ListCalls);
    }

    private sealed class FakeAuditLogRepository : IAuditLogRepository
    {
        public List<AuditLogEntry> Entries { get; } = [];

        public int CountCalls { get; private set; }

        public int ListCalls { get; private set; }

        public int AppendCalls { get; private set; }

        public string? LastAction { get; private set; }

        public string? LastEntityType { get; private set; }

        public DateTimeOffset? LastFromUtc { get; private set; }

        public DateTimeOffset? LastToExclusiveUtc { get; private set; }

        public int LastOffset { get; private set; }

        public int LastLimit { get; private set; }

        public Task AppendAsync(AuditLogEntry entry, CancellationToken cancellationToken)
        {
            AppendCalls++;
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
            CancellationToken cancellationToken)
        {
            ListCalls++;
            Capture(action, entityType, fromUtc, toUtcExclusive);
            LastOffset = offset;
            LastLimit = limit;
            var items = Filter(action, entityType, fromUtc, toUtcExclusive)
                .OrderByDescending(entry => entry.OccurredAtUtc)
                .ThenByDescending(entry => entry.Id)
                .Skip(offset)
                .Take(limit)
                .ToList();
            return Task.FromResult<IReadOnlyList<AuditLogEntry>>(items);
        }

        public Task<int> CountAsync(
            string? action,
            string? entityType,
            DateTimeOffset? fromUtc,
            DateTimeOffset? toUtcExclusive,
            CancellationToken cancellationToken)
        {
            CountCalls++;
            Capture(action, entityType, fromUtc, toUtcExclusive);
            return Task.FromResult(Filter(action, entityType, fromUtc, toUtcExclusive).Count());
        }

        private void Capture(
            string? action,
            string? entityType,
            DateTimeOffset? fromUtc,
            DateTimeOffset? toUtcExclusive)
        {
            LastAction = action;
            LastEntityType = entityType;
            LastFromUtc = fromUtc;
            LastToExclusiveUtc = toUtcExclusive;
        }

        private IEnumerable<AuditLogEntry> Filter(
            string? action,
            string? entityType,
            DateTimeOffset? fromUtc,
            DateTimeOffset? toUtcExclusive) =>
            Entries
                .Where(entry => action is null || entry.Action == action)
                .Where(entry => entityType is null || entry.EntityType == entityType)
                .Where(entry => fromUtc is null || entry.OccurredAtUtc >= fromUtc)
                .Where(entry => toUtcExclusive is null || entry.OccurredAtUtc < toUtcExclusive);
    }

    private sealed class FakeUserRepository(params User[] users) : IUserRepository
    {
        public int ListCalls { get; private set; }

        public Task<User?> FindByUsernameAsync(string normalizedUsername, CancellationToken cancellationToken) =>
            Task.FromResult<User?>(null);

        public Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(users.FirstOrDefault(user => user.Id == id));

        public Task<bool> UsernameExistsAsync(string normalizedUsername, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task AddAsync(User user, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task RegisterFailedLoginAsync(
            Guid userId, DateTimeOffset now, int threshold, TimeSpan lockoutDuration, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task RegisterSuccessfulLoginAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken)
        {
            ListCalls++;
            return Task.FromResult<IReadOnlyList<User>>(users);
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
