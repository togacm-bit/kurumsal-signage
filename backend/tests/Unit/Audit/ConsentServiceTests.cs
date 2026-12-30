using System.Reflection;
using KurumsalSignage.Application.Audit;
using KurumsalSignage.Application.Audit.Abstractions;
using KurumsalSignage.Application.Identity.Abstractions;
using KurumsalSignage.Domain.Audit;
using KurumsalSignage.Domain.Identity;

namespace KurumsalSignage.UnitTests.Audit;

public sealed class ConsentServiceTests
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

    private static ConsentLogEntry Entry(
        Guid userId,
        string type,
        string eventName,
        DateTimeOffset? at = null) =>
        ConsentLogEntry.Create(userId, type, eventName, ConsentLogRules.TextVersion, at ?? Now);

    private static (ConsentService Service, FakeConsentLogRepository Consents, FakeUserRepository Users) Create(
        params User[] users)
    {
        var consents = new FakeConsentLogRepository();
        var userRepo = new FakeUserRepository(users);
        return (new ConsentService(consents, userRepo, new SequentialClock(Now)), consents, userRepo);
    }

    [Fact]
    public async Task GetMyConsent_ReturnsTextsVersionsAndStatuses()
    {
        foreach (var role in new[] { UserRole.Admin, UserRole.SafetySpecialist, UserRole.Participant })
        {
            var user = NewUser($"user-{role}", "Kullanıcı", role);
            var (service, consents, _) = Create(user);
            consents.Entries.Add(Entry(user.Id, ConsentLogEntry.TypeAudio, ConsentLogEntry.EventGranted));
            consents.Entries.Add(Entry(
                user.Id, ConsentLogEntry.TypeVideo, ConsentLogEntry.EventGranted, Now.AddMinutes(1)));
            consents.Entries.Add(Entry(
                user.Id, ConsentLogEntry.TypeVideo, ConsentLogEntry.EventWithdrawn, Now.AddMinutes(2)));

            var result = await service.GetMyConsentAsync(user.Id, role, CancellationToken.None);

            Assert.True(result.Succeeded);
            var items = result.Value!.Items;
            Assert.Equal(2, items.Count);

            var audio = items[0];
            Assert.Equal("audio", audio.Type);
            Assert.Equal("Ses", audio.TypeLabel);
            Assert.Equal("v1", audio.TextVersion);
            Assert.Contains("ses", audio.Text, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(ConsentLogRules.StatusGranted, audio.Status);
            Assert.Equal("Verildi", audio.StatusLabel);

            var video = items[1];
            Assert.Equal("video", video.Type);
            Assert.Equal("Görüntü", video.TypeLabel);
            Assert.Equal("v1", video.TextVersion);
            Assert.Contains("görüntü", video.Text, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(ConsentLogRules.StatusWithdrawn, video.Status);
            Assert.Equal("Geri çekildi", video.StatusLabel);

            Assert.Equal(0, consents.AppendCalls);
        }
    }

    [Fact]
    public async Task GetMyConsent_ForbidsViewer()
    {
        var viewer = NewUser("ekran", "Ekran", UserRole.Viewer);
        var (service, consents, _) = Create(viewer);

        var viewerResult = await service.GetMyConsentAsync(viewer.Id, UserRole.Viewer, CancellationToken.None);
        Assert.False(viewerResult.Succeeded);
        Assert.Equal("forbidden", viewerResult.Error!.Code);

        var emptyId = await service.GetMyConsentAsync(Guid.Empty, UserRole.Admin, CancellationToken.None);
        Assert.False(emptyId.Succeeded);
        Assert.Equal("forbidden", emptyId.Error!.Code);
        Assert.Equal(0, consents.ListCalls);
    }

    [Fact]
    public async Task SubmitEvent_GrantAndWithdraw_AppendEvents()
    {
        var participant = NewUser("katilimci", "Katılımcı", UserRole.Participant);
        var (service, consents, _) = Create(participant);

        // Hiç olayı olmayan tür "Verilmedi"dir.
        var initial = await service.GetMyConsentAsync(participant.Id, UserRole.Participant, CancellationToken.None);
        Assert.Equal(ConsentLogRules.StatusNotGiven, initial.Value!.Items[0].Status);
        Assert.Equal("Verilmedi", initial.Value.Items[0].StatusLabel);

        var grantedAudio = await service.SubmitEventAsync(
            participant.Id, UserRole.Participant, "audio", "granted", CancellationToken.None);
        Assert.True(grantedAudio.Succeeded);
        Assert.Equal(ConsentLogRules.StatusGranted, grantedAudio.Value!.Items[0].Status);
        Assert.Equal(ConsentLogRules.StatusNotGiven, grantedAudio.Value.Items[1].Status);

        var grantedVideo = await service.SubmitEventAsync(
            participant.Id, UserRole.Participant, "video", "granted", CancellationToken.None);
        Assert.True(grantedVideo.Succeeded);
        Assert.Equal(ConsentLogRules.StatusGranted, grantedVideo.Value!.Items[1].Status);

        var withdrawnAudio = await service.SubmitEventAsync(
            participant.Id, UserRole.Participant, "audio", "withdrawn", CancellationToken.None);
        Assert.True(withdrawnAudio.Succeeded);
        Assert.Equal(ConsentLogRules.StatusWithdrawn, withdrawnAudio.Value!.Items[0].Status);
        Assert.Equal("Geri çekildi", withdrawnAudio.Value.Items[0].StatusLabel);
        Assert.Equal(ConsentLogRules.StatusGranted, withdrawnAudio.Value.Items[1].Status);

        Assert.Equal(3, consents.AppendCalls);
        Assert.Equal(3, consents.Entries.Count);
        Assert.Equal(
            new[] { "audio:granted", "video:granted", "audio:withdrawn" },
            consents.Entries.Select(entry => $"{entry.ConsentType}:{entry.Event}").ToArray());
        Assert.Equal(
            new[] { Now, Now.AddMinutes(1), Now.AddMinutes(2) },
            consents.Entries.Select(entry => entry.OccurredAtUtc).ToArray());
        Assert.All(consents.Entries, entry =>
        {
            Assert.Equal(participant.Id, entry.UserId);
            Assert.Equal("v1", entry.TextVersion);
        });
    }

    [Fact]
    public async Task SubmitEvent_RepeatedState_IsNoOp()
    {
        var admin = NewUser("admin", "Yönetici", UserRole.Admin);
        var (service, consents, _) = Create(admin);

        // Hiç verilmemiş tür için geri çekme no-op.
        var withdrawNever = await service.SubmitEventAsync(
            admin.Id, UserRole.Admin, "video", "withdrawn", CancellationToken.None);
        Assert.True(withdrawNever.Succeeded);
        Assert.Equal(ConsentLogRules.StatusNotGiven, withdrawNever.Value!.Items[1].Status);
        Assert.Equal(0, consents.AppendCalls);

        var grant = await service.SubmitEventAsync(
            admin.Id, UserRole.Admin, "audio", "granted", CancellationToken.None);
        Assert.True(grant.Succeeded);
        Assert.Equal(1, consents.AppendCalls);

        // Zaten verilmiş rızayı yeniden verme no-op.
        var grantAgain = await service.SubmitEventAsync(
            admin.Id, UserRole.Admin, "audio", "granted", CancellationToken.None);
        Assert.True(grantAgain.Succeeded);
        Assert.Equal(ConsentLogRules.StatusGranted, grantAgain.Value!.Items[0].Status);
        Assert.Equal(1, consents.AppendCalls);

        var withdraw = await service.SubmitEventAsync(
            admin.Id, UserRole.Admin, "audio", "withdrawn", CancellationToken.None);
        Assert.True(withdraw.Succeeded);
        Assert.Equal(2, consents.AppendCalls);

        // Zaten geri çekilmiş rızayı yeniden geri çekme no-op.
        var withdrawAgain = await service.SubmitEventAsync(
            admin.Id, UserRole.Admin, "audio", "withdrawn", CancellationToken.None);
        Assert.True(withdrawAgain.Succeeded);
        Assert.Equal(ConsentLogRules.StatusWithdrawn, withdrawAgain.Value!.Items[0].Status);
        Assert.Equal(2, consents.AppendCalls);
    }

    [Fact]
    public async Task SubmitEvent_RejectsUnknownValues_AndForbidsViewer()
    {
        var participant = NewUser("katilimci", "Katılımcı", UserRole.Participant);
        var viewer = NewUser("ekran", "Ekran", UserRole.Viewer);
        var (service, consents, _) = Create(participant, viewer);

        var badType = await service.SubmitEventAsync(
            participant.Id, UserRole.Participant, "biometric", "granted", CancellationToken.None);
        Assert.Equal("invalid_type", badType.Error!.Code);

        var missingType = await service.SubmitEventAsync(
            participant.Id, UserRole.Participant, null, "granted", CancellationToken.None);
        Assert.Equal("invalid_type", missingType.Error!.Code);

        var badEvent = await service.SubmitEventAsync(
            participant.Id, UserRole.Participant, "audio", "revoked", CancellationToken.None);
        Assert.Equal("invalid_event", badEvent.Error!.Code);

        var missingEvent = await service.SubmitEventAsync(
            participant.Id, UserRole.Participant, "audio", null, CancellationToken.None);
        Assert.Equal("invalid_event", missingEvent.Error!.Code);

        var viewerSubmit = await service.SubmitEventAsync(
            viewer.Id, UserRole.Viewer, "audio", "granted", CancellationToken.None);
        Assert.Equal("forbidden", viewerSubmit.Error!.Code);

        var emptyUser = await service.SubmitEventAsync(
            Guid.Empty, UserRole.Admin, "audio", "granted", CancellationToken.None);
        Assert.Equal("forbidden", emptyUser.Error!.Code);

        Assert.Equal(0, consents.AppendCalls);
    }

    [Fact]
    public async Task ListRecords_OrdersPersonnelUsersAndDerivesLatestState()
    {
        var zeynep = NewUser("zeynep", "Zeynep Yönetici", UserRole.Admin);
        var ali = NewUser("ali", "Ali İSG", UserRole.SafetySpecialist);
        var ayse = NewUser("ayse", "Ayşe Katılımcı", UserRole.Participant, active: false);
        var mehmet = NewUser("mehmet", "Mehmet Katılımcı", UserRole.Participant);
        var viewer = NewUser("ekran", "Ekran Cihazı", UserRole.Viewer);
        var orphanId = Guid.NewGuid();
        var (service, consents, users) = Create(zeynep, ali, ayse, mehmet, viewer);

        consents.Entries.Add(Entry(ayse.Id, ConsentLogEntry.TypeAudio, ConsentLogEntry.EventGranted, Now));
        consents.Entries.Add(Entry(
            ayse.Id, ConsentLogEntry.TypeAudio, ConsentLogEntry.EventWithdrawn, Now.AddMinutes(2)));
        consents.Entries.Add(Entry(
            ayse.Id, ConsentLogEntry.TypeVideo, ConsentLogEntry.EventGranted, Now.AddMinutes(3)));
        consents.Entries.Add(Entry(ali.Id, ConsentLogEntry.TypeVideo, ConsentLogEntry.EventGranted, Now.AddMinutes(4)));
        consents.Entries.Add(Entry(viewer.Id, ConsentLogEntry.TypeAudio, ConsentLogEntry.EventGranted, Now));
        consents.Entries.Add(Entry(orphanId, ConsentLogEntry.TypeAudio, ConsentLogEntry.EventGranted, Now.AddMinutes(5)));

        var result = await service.ListRecordsAsync(UserRole.Admin, CancellationToken.None);

        Assert.True(result.Succeeded);
        var rows = result.Value!.Items;
        Assert.Equal(10, rows.Count);
        // Kullanıcı adı A→Z (Ordinal) sırası; aynı kullanıcıda Ses → Görüntü; Viewers hariç; yetim kayıt sonda.
        Assert.Equal(
            new[]
            {
                "ali:audio", "ali:video",
                "ayse:audio", "ayse:video",
                "mehmet:audio", "mehmet:video",
                "zeynep:audio", "zeynep:video",
                $"{orphanId}:audio", $"{orphanId}:video"
            },
            rows.Select(row => $"{row.Username ?? row.UserId.ToString()}:{row.Type}").ToArray());

        var aliRow = rows[0];
        Assert.Equal("ali", aliRow.Username);
        Assert.Equal("Ali İSG", aliRow.DisplayName);
        Assert.Equal("Ses", aliRow.TypeLabel);
        Assert.Equal(ConsentLogRules.StatusNotGiven, aliRow.Status);
        Assert.Equal("Verilmedi", aliRow.StatusLabel);
        Assert.Null(aliRow.LastEventAtUtc);

        var aliVideo = rows[1];
        Assert.Equal("video", aliVideo.Type);
        Assert.Equal("Görüntü", aliVideo.TypeLabel);
        Assert.Equal(ConsentLogRules.StatusGranted, aliVideo.Status);
        Assert.Equal("Verildi", aliVideo.StatusLabel);
        Assert.Equal(Now.AddMinutes(4), aliVideo.LastEventAtUtc);

        // Pasif kullanıcı adıyla görünür; en son olay (geri çekme) durumu belirler.
        var ayseAudio = rows[2];
        Assert.Equal("ayse", ayseAudio.Username);
        Assert.Equal("Ayşe Katılımcı", ayseAudio.DisplayName);
        Assert.Equal(ConsentLogRules.StatusWithdrawn, ayseAudio.Status);
        Assert.Equal("Geri çekildi", ayseAudio.StatusLabel);
        Assert.Equal(Now.AddMinutes(2), ayseAudio.LastEventAtUtc);

        Assert.Equal(ConsentLogRules.StatusGranted, rows[3].Status);

        var orphanAudio = rows[8];
        Assert.Equal(orphanId, orphanAudio.UserId);
        Assert.Null(orphanAudio.Username);
        Assert.Null(orphanAudio.DisplayName);
        Assert.Equal(ConsentLogRules.StatusGranted, orphanAudio.Status);
        Assert.Equal(Now.AddMinutes(5), orphanAudio.LastEventAtUtc);

        Assert.DoesNotContain(rows, row => row.UserId == viewer.Id);
        Assert.Equal(1, users.ListCalls);
        Assert.Equal(1, consents.ListCalls);
        Assert.Equal(0, consents.AppendCalls);
    }

    [Fact]
    public async Task ListRecords_ForbidsNonAdmin()
    {
        var participant = NewUser("katilimci", "Katılımcı", UserRole.Participant);
        var (service, _, _) = Create(participant);

        foreach (var role in new[] { UserRole.SafetySpecialist, UserRole.Participant, UserRole.Viewer })
        {
            var result = await service.ListRecordsAsync(role, CancellationToken.None);
            Assert.False(result.Succeeded);
            Assert.Equal("forbidden", result.Error!.Code);
        }
    }

    [Fact]
    public async Task ReadsAndWrites_DoNotTouchAuditLog()
    {
        // ConsentService'in audit deposuna bağımlılığı yoktur; audit loga yazamaz (spec 0017 AC-8).
        var constructorTypes = typeof(ConsentService)
            .GetConstructors(BindingFlags.Public | BindingFlags.Instance)
            .SelectMany(ctor => ctor.GetParameters())
            .Select(parameter => parameter.ParameterType)
            .ToArray();
        Assert.DoesNotContain(typeof(IAuditLogRepository), constructorTypes);

        var admin = NewUser("admin", "Yönetici", UserRole.Admin);
        var (service, consents, _) = Create(admin);

        await service.GetMyConsentAsync(admin.Id, UserRole.Admin, CancellationToken.None);
        await service.SubmitEventAsync(admin.Id, UserRole.Admin, "audio", "granted", CancellationToken.None);
        await service.ListRecordsAsync(UserRole.Admin, CancellationToken.None);

        Assert.Equal(1, consents.AppendCalls);
        Assert.Single(consents.Entries);
    }

    private sealed class SequentialClock(DateTimeOffset start) : TimeProvider
    {
        private int _calls;

        public override DateTimeOffset GetUtcNow() => start.AddMinutes(_calls++);
    }

    private sealed class FakeConsentChangeObserver(List<string> log) : IConsentChangeObserver
    {
        public Task PrepareChangeAsync(
            Guid userId,
            UserRole role,
            string consentType,
            bool granted,
            CancellationToken cancellationToken)
        {
            log.Add($"prepare:{consentType}:{granted}");
            return Task.CompletedTask;
        }

        public Task OnCommittedAsync(
            Guid userId,
            UserRole role,
            string consentType,
            bool granted,
            CancellationToken cancellationToken)
        {
            log.Add($"committed:{consentType}:{granted}");
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task SubmitEvent_PreparesOutboxBeforeAppend_AndNotifiesAfter()
    {
        var user = NewUser("user-observer", "Kullanıcı", UserRole.Participant);
        var log = new List<string>();
        var consents = new FakeConsentLogRepository(log);
        var service = new ConsentService(
            consents,
            new FakeUserRepository([user]),
            new SequentialClock(Now),
            new FakeConsentChangeObserver(log));
        consents.Entries.Add(Entry(user.Id, ConsentLogEntry.TypeAudio, ConsentLogEntry.EventGranted));

        var result = await service.SubmitEventAsync(
            user.Id,
            UserRole.Participant,
            ConsentLogEntry.TypeAudio,
            ConsentLogEntry.EventWithdrawn,
            CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal(
            ["prepare:audio:False", "append", "committed:audio:False"],
            log);
    }

    private sealed class FakeConsentLogRepository(List<string>? log = null) : IConsentLogRepository
    {
        public List<ConsentLogEntry> Entries { get; } = [];

        public int ListCalls { get; private set; }

        public int AppendCalls { get; private set; }

        public Task AppendAsync(ConsentLogEntry entry, CancellationToken cancellationToken)
        {
            AppendCalls++;
            log?.Add("append");
            Entries.Add(entry);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ConsentLogEntry>> ListAsync(Guid? userId, CancellationToken cancellationToken)
        {
            ListCalls++;
            IReadOnlyList<ConsentLogEntry> items = Entries
                .Where(entry => userId is null || entry.UserId == userId)
                .OrderByDescending(entry => entry.OccurredAtUtc)
                .ThenByDescending(entry => entry.Id)
                .ToList();
            return Task.FromResult(items);
        }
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
