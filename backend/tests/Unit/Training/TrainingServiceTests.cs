using System.Reflection;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Application.Signage.Abstractions;
using KurumsalSignage.Application.Training;
using KurumsalSignage.Application.Training.Abstractions;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Signage;
using KurumsalSignage.Domain.Training;

namespace KurumsalSignage.UnitTests.Training;

public sealed class TrainingServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);

    private static readonly TrainingActor AdminActor = new(Guid.CreateVersion7(), "Sistem Yöneticisi", UserRole.Admin);
    private static readonly TrainingActor SpecialistActor = new(Guid.CreateVersion7(), "İSG Sorumlusu", UserRole.SafetySpecialist);
    private static readonly TrainingActor ViewerActor = new(Guid.CreateVersion7(), "Ekran", UserRole.Viewer);

    private static TrainingActor ParticipantActor(string name = "Katılımcı") =>
        new(Guid.CreateVersion7(), name, UserRole.Participant);

    private sealed class Harness
    {
        public FakeTrainingSessionRepository Sessions { get; } = new();
        public FakeSignageContentRepository Contents { get; } = new();
        public FakeContentFileStorage Storage { get; } = new();
        public FakeTrainingNotifier Notifier { get; } = new();
        public FixedClock Clock { get; } = new(Now);
        public TrainingService Service => new(Sessions, Notifier, Contents, Storage, Clock);
    }

    private static SignageContent NewContent(
        SignageContentType type,
        string title,
        bool active = true,
        string? storedFile = null,
        string? mediaType = null)
    {
        var body = type is SignageContentType.Text or SignageContentType.Slide ? "Gövde" : null;
        var url = type == SignageContentType.WebPage ? "https://example.com" : null;
        var content = SignageContent.Create(
            Guid.CreateVersion7(), type, title, body, url, 10, active, 1, Now);
        if (storedFile is not null)
        {
            content.SetMedia(storedFile, mediaType ?? "image/png", 4, Now);
        }

        return content;
    }

    private static TrainingPresentationSeed Seed(string title = "İçerik", string? media = null) =>
        new(Guid.CreateVersion7(), SignageContentType.Text, title, "Gövde", null, media, media is null ? null : "image/png", media is null ? null : 4);

    private static TrainingSession ActiveWithPresentation(params TrainingPresentationSeed[] seeds) =>
        TrainingSession.Start("Aktif oturum", null, ["forklift"], seeds, Now);

    private static TrainingSessionInput Input(IReadOnlyList<string>? contentIds, string? equipment = "forklift") =>
        new("Konu", null, equipment is null ? null : [equipment], contentIds);

    [Fact]
    public async Task StartSession_ValidatesContentSelectionWithTurkishErrors()
    {
        var harness = new Harness();
        var active = NewContent(SignageContentType.Text, "Görünür");
        var passive = NewContent(SignageContentType.Text, "Pasif", active: false);
        harness.Contents.Add(active);
        harness.Contents.Add(passive);
        var unknown = Guid.CreateVersion7().ToString();
        var service = harness.Service;

        var badGuid = await service.StartSessionAsync(AdminActor, Input(["not-a-guid"]), CancellationToken.None);
        Assert.False(badGuid.Succeeded);
        Assert.Equal("training_presentation_invalid", badGuid.Error!.Code);
        Assert.Contains("Geçersiz", badGuid.Error.Message);

        var emptyGuid = await service.StartSessionAsync(AdminActor, Input([""]), CancellationToken.None);
        Assert.Equal("training_presentation_invalid", emptyGuid.Error!.Code);

        var duplicate = await service.StartSessionAsync(
            AdminActor,
            Input([active.Id.ToString(), active.Id.ToString()]),
            CancellationToken.None);
        Assert.Equal("training_presentation_duplicate", duplicate.Error!.Code);
        Assert.Contains("birden fazla", duplicate.Error.Message);

        var tooMany = await service.StartSessionAsync(
            AdminActor,
            Input(Enumerable.Range(1, TrainingSession.MaxPresentationItems + 1)
                .Select(_ => Guid.CreateVersion7().ToString()).ToList()),
            CancellationToken.None);
        Assert.Equal("training_presentation_limit", tooMany.Error!.Code);
        Assert.Contains("50", tooMany.Error.Message);

        var missing = await service.StartSessionAsync(AdminActor, Input([unknown]), CancellationToken.None);
        Assert.Equal("training_presentation_invalid", missing.Error!.Code);
        Assert.Contains("bulunamadı veya aktif değil", missing.Error.Message);

        var inactive = await service.StartSessionAsync(AdminActor, Input([passive.Id.ToString()]), CancellationToken.None);
        Assert.Equal("training_presentation_invalid", inactive.Error!.Code);

        // Hiçbir geçersiz istek oturum açmadı veya dosya kopyalamadı.
        Assert.Null(harness.Sessions.Active);
        Assert.Equal(0, harness.Sessions.SaveCalls);
        Assert.Empty(harness.Storage.SavedFiles);
        Assert.Empty(harness.Notifier.SessionSnapshots);
    }

    [Fact]
    public async Task StartSession_CopiesMediaKeepsOrderAndPublishesContentFreeSnapshot()
    {
        var harness = new Harness();
        var text = NewContent(SignageContentType.Text, "Metin içeriği");
        var image = NewContent(SignageContentType.Image, "Görsel içerik", storedFile: "source.png", mediaType: "image/png");
        var web = NewContent(SignageContentType.WebPage, "Web içeriği");
        harness.Contents.Add(text);
        harness.Contents.Add(image);
        harness.Contents.Add(web);
        harness.Storage.Put("source.png", [1, 2, 3, 4]);

        var result = await harness.Service.StartSessionAsync(
            SpecialistActor,
            Input([web.Id.ToString(), text.Id.ToString(), image.Id.ToString()]),
            CancellationToken.None);

        Assert.True(result.Succeeded);
        var view = result.Value!;
        Assert.NotNull(view.Presentation);
        Assert.Equal(1, view.Presentation!.Position);
        Assert.Equal(3, view.Presentation.Total);
        Assert.Equal(SignageContentType.WebPage, view.Presentation.Type);
        Assert.Equal("Web içeriği", view.Presentation.Title);
        Assert.Equal("https://example.com", view.Presentation.Url);

        // Düzen (seçim sırası) ve anlık görüntü alanları korunur.
        var session = harness.Sessions.Active!;
        Assert.Equal(["Web içeriği", "Metin içeriği", "Görsel içerik"], session.PresentationItems.Select(i => i.Title).ToArray());
        var copiedName = session.PresentationItems[2].MediaFileName;
        Assert.NotNull(copiedName);
        Assert.NotEqual("source.png", copiedName);
        Assert.True(harness.Storage.Contains(copiedName!));
        Assert.True(harness.Storage.Contains("source.png"));
        Assert.Equal("image/png", session.PresentationItems[2].MediaContentType);

        // Yayınlanan SessionChanged payload'ı içeriksizdir: yalnız konum/sayı sinyali taşır.
        var snapshot = Assert.Single(harness.Notifier.SessionSnapshots);
        Assert.NotNull(snapshot);
        Assert.Equal(1, snapshot!.PresentationPosition);
        Assert.Equal(3, snapshot.PresentationTotal);
        var snapshotProperties = typeof(TrainingSessionSnapshot).GetProperties()
            .Select(property => property.Name)
            .ToList();
        Assert.DoesNotContain("Presentation", snapshotProperties);
        Assert.DoesNotContain("Body", snapshotProperties);
        Assert.DoesNotContain("Url", snapshotProperties);
        Assert.DoesNotContain("MediaUrl", snapshotProperties);

        // Sonraki görünüm medya adresini yalnız yetkili medya ucuna verir.
        harness.Clock.Set(Now.AddSeconds(1));
        var next = await harness.Service.MoveNextAsync(SpecialistActor, CancellationToken.None);
        var second = await harness.Service.MoveNextAsync(SpecialistActor, CancellationToken.None);
        Assert.True(next.Succeeded && second.Succeeded);
        var presentation = second.Value!.Presentation!;
        Assert.Equal(3, presentation.Position);
        Assert.Equal(TrainingPresentationUrls.File(session.Id, 3), presentation.MediaUrl);
        Assert.DoesNotContain(copiedName!, presentation.MediaUrl);
    }

    [Fact]
    public async Task StartSession_AlreadyActiveOrConflict_CleansCopiedFiles()
    {
        var harness = new Harness();
        var image = NewContent(SignageContentType.Image, "Görsel", storedFile: "source.png", mediaType: "image/png");
        harness.Contents.Add(image);
        harness.Storage.Put("source.png", [1, 2, 3, 4]);

        // Aktif oturum varken kopyalama hiç yapılmaz.
        harness.Sessions.Active = ActiveWithPresentation();
        var activeResult = await harness.Service.StartSessionAsync(
            AdminActor,
            Input([image.Id.ToString()]),
            CancellationToken.None);
        Assert.Equal("already_active", activeResult.Error!.Code);
        Assert.Empty(harness.Storage.SavedFiles);

        // Kaydetme çakışması: tüm denemeler tükenince kopyalanan dosyalar silinir, kaynak kalır.
        harness.Sessions.Active = null;
        harness.Sessions.ThrowConflictOnSave = true;
        var conflict = await harness.Service.StartSessionAsync(
            AdminActor,
            Input([image.Id.ToString()]),
            CancellationToken.None);
        Assert.Equal("operation_conflict", conflict.Error!.Code);
        Assert.True(harness.Storage.Contains("source.png"));
        Assert.Equal(1, harness.Storage.CountFiles());
        Assert.Single(harness.Storage.SavedFiles);
    }

    [Fact]
    public async Task StartSession_UnexpectedCopyFailure_CleansPartiallyCopiedFiles()
    {
        var harness = new Harness();
        var first = NewContent(SignageContentType.Image, "Birinci görsel", storedFile: "source-1.png", mediaType: "image/png");
        var second = NewContent(SignageContentType.Image, "İkinci görsel", storedFile: "source-2.png", mediaType: "image/png");
        harness.Contents.Add(first);
        harness.Contents.Add(second);
        harness.Storage.Put("source-1.png", [1, 2, 3, 4]);
        harness.Storage.Put("source-2.png", [5, 6, 7, 8]);

        // İkinci kopyalama istek iptaliyle kesilir; ilk kopya diskte kalmamalı (inceleme L-1).
        harness.Storage.ThrowOnSaveNumber = 2;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => harness.Service.StartSessionAsync(
            AdminActor,
            Input([first.Id.ToString(), second.Id.ToString()]),
            CancellationToken.None));

        Assert.Single(harness.Storage.SavedFiles);
        Assert.True(harness.Storage.Contains("source-1.png"));
        Assert.True(harness.Storage.Contains("source-2.png"));
        Assert.Equal(2, harness.Storage.CountFiles());
        Assert.Null(harness.Sessions.Active);
        Assert.Empty(harness.Notifier.SessionSnapshots);
    }

    [Fact]
    public async Task MoveNextAndPrevious_AuthorizeOrderBoundariesAndConflict()
    {
        var harness = new Harness();

        // Yetkisiz roller reddedilir.
        foreach (var actor in new[] { ViewerActor, ParticipantActor() })
        {
            var forbidden = await harness.Service.MoveNextAsync(actor, CancellationToken.None);
            Assert.Equal("forbidden", forbidden.Error!.Code);
        }

        // Aktif oturum veya sunum yokken 409 presentation_unavailable.
        var none = await harness.Service.MoveNextAsync(AdminActor, CancellationToken.None);
        Assert.Equal("presentation_unavailable", none.Error!.Code);
        harness.Sessions.Active = TrainingSession.Start("Sunumsuz", null, ["forklift"], Now);
        var noPresentation = await harness.Service.MovePreviousAsync(AdminActor, CancellationToken.None);
        Assert.Equal("presentation_unavailable", noPresentation.Error!.Code);

        harness.Sessions.Active = ActiveWithPresentation(Seed("Birinci"), Seed("İkinci"), Seed("Üçüncü"));
        var beforeSaves = harness.Sessions.SaveCalls;
        var firstPrevious = await harness.Service.MovePreviousAsync(AdminActor, CancellationToken.None);
        Assert.True(firstPrevious.Succeeded);
        Assert.Equal(1, firstPrevious.Value!.Presentation!.Position);
        Assert.Equal(beforeSaves, harness.Sessions.SaveCalls);
        Assert.Equal(beforeSaves, harness.Sessions.SaveCalls);
        Assert.Empty(harness.Notifier.SessionSnapshots);

        var next = await harness.Service.MoveNextAsync(AdminActor, CancellationToken.None);
        Assert.Equal(2, next.Value!.Presentation!.Position);
        Assert.Equal("İkinci", next.Value.Presentation.Title);
        Assert.Single(harness.Notifier.SessionSnapshots);
        Assert.Equal(2, harness.Notifier.SessionSnapshots[0]!.PresentationPosition);

        Assert.True((await harness.Service.MoveNextAsync(AdminActor, CancellationToken.None)).Succeeded);
        var savesAtEnd = harness.Sessions.SaveCalls;
        var snapshotsAtEnd = harness.Notifier.SessionSnapshots.Count;
        var lastNext = await harness.Service.MoveNextAsync(AdminActor, CancellationToken.None);
        Assert.True(lastNext.Succeeded);
        Assert.Equal(3, lastNext.Value!.Presentation!.Position);
        Assert.Equal(savesAtEnd, harness.Sessions.SaveCalls);
        Assert.Equal(snapshotsAtEnd, harness.Notifier.SessionSnapshots.Count);

        var previous = await harness.Service.MovePreviousAsync(AdminActor, CancellationToken.None);
        Assert.Equal(2, previous.Value!.Presentation!.Position);

        // Eşzamanlı çakışma: 409 presentation_conflict, retry yok.
        harness.Sessions.ThrowConflictOnSave = true;
        var conflict = await harness.Service.MoveNextAsync(AdminActor, CancellationToken.None);
        Assert.Equal("presentation_conflict", conflict.Error!.Code);
        Assert.Contains("yenileyin", conflict.Error.Message);
        Assert.Equal(3, harness.Notifier.SessionSnapshots.Count);
    }

    [Fact]
    public async Task ParticipantCurrent_ShowsPresentationOnlyWhileJoinedOpen()
    {
        var harness = new Harness();
        var session = ActiveWithPresentation(Seed("Birinci"));
        harness.Sessions.Active = session;
        var participant = ParticipantActor("Ayşe Yılmaz");
        var service = harness.Service;

        var before = await service.GetParticipantCurrentAsync(participant, CancellationToken.None);
        Assert.True(before.Succeeded);
        Assert.Null(before.Value!.ActiveSession!.Presentation);

        harness.Sessions.Participations.Add(TrainingParticipation.Create(session.Id, participant.UserId, "Ayşe Yılmaz", Now));
        var joined = await service.GetParticipantCurrentAsync(participant, CancellationToken.None);
        Assert.NotNull(joined.Value!.ActiveSession!.Presentation);
        Assert.Equal("Birinci", joined.Value.ActiveSession.Presentation!.Title);
        Assert.Equal(1, joined.Value.ActiveSession.Presentation.Position);
        Assert.Equal(1, joined.Value.ActiveSession.Presentation.Total);

        harness.Sessions.Participations[0].Leave(Now.AddMinutes(1));
        var left = await service.GetParticipantCurrentAsync(participant, CancellationToken.None);
        Assert.Null(left.Value!.ActiveSession!.Presentation);
    }

    [Fact]
    public async Task OpenPresentationFile_EnforcesRoleAndParticipationBoundaries()
    {
        var harness = new Harness();
        var image = NewContent(SignageContentType.Image, "Görsel", storedFile: "source.png", mediaType: "image/png");
        harness.Contents.Add(image);
        harness.Storage.Put("source.png", [1, 2, 3, 4]);
        Assert.True((await harness.Service.StartSessionAsync(AdminActor, Input([image.Id.ToString()]), CancellationToken.None)).Succeeded);
        var session = harness.Sessions.Active!;
        var copiedName = session.PresentationItems[0].MediaFileName!;
        var url = TrainingPresentationUrls.File(session.Id, 1);

        async Task<ServiceResult<ContentFileDownload>> Open(TrainingActor actor, int position = 1, Guid? sessionId = null)
        {
            var result = await harness.Service.OpenPresentationFileAsync(
                actor, sessionId ?? session.Id, position, CancellationToken.None);
            result.Value?.Content.Dispose();
            return result;
        }

        // Yönetici, İSG Sorumlusu ve Görüntüleyici dosyayı açar.
        foreach (var actor in new[] { AdminActor, SpecialistActor, ViewerActor })
        {
            var ok = await Open(actor);
            Assert.True(ok.Succeeded);
            Assert.Equal("image/png", ok.Value!.ContentType);
            Assert.Equal(4, ok.Value.Length);
        }

        // Katılmamış katılımcı içeriğe erişemez; katılınca yalnız o anki pozisyonu açabilir.
        var participant = ParticipantActor();
        var unjoined = await Open(participant);
        Assert.Equal("forbidden", unjoined.Error!.Code);

        harness.Sessions.Participations.Add(TrainingParticipation.Create(session.Id, participant.UserId, "Katılımcı", Now));
        var joined = await Open(participant);
        Assert.True(joined.Succeeded);

        var otherPosition = await Open(participant, position: 2);
        Assert.Equal("forbidden", otherPosition.Error!.Code);

        // Ayrılan katılımcı erişemez.
        harness.Sessions.Participations[0].Leave(Now.AddMinutes(1));
        var left = await Open(participant);
        Assert.Equal("forbidden", left.Error!.Code);

        // Geçersiz oturum/pozisyon ve sonlanmış oturum 404 (Türkçe).
        var unknownSession = await Open(AdminActor, sessionId: Guid.CreateVersion7());
        Assert.Equal("presentation_not_found", unknownSession.Error!.Code);
        Assert.Contains("bulunamadı", unknownSession.Error.Message);
        var unknownPosition = await Open(AdminActor, position: 99);
        Assert.Equal("presentation_not_found", unknownPosition.Error!.Code);

        // Dosya depoda yoksa 404.
        harness.Storage.Delete(copiedName);
        var missingFile = await Open(AdminActor);
        Assert.Equal("presentation_not_found", missingFile.Error!.Code);

        // Bitmiş oturum 404.
        harness.Storage.Put(copiedName, [1, 2, 3, 4]);
        session.End(Now.AddMinutes(2));
        var ended = await Open(AdminActor);
        Assert.Equal("presentation_not_found", ended.Error!.Code);
        Assert.StartsWith($"/api/training/presentation/{session.Id}/items/1/file", url);
    }

    [Fact]
    public async Task EndSession_DeletesCopiedMediaButKeepsLibrarySource()
    {
        var harness = new Harness();
        var image = NewContent(SignageContentType.Image, "Görsel", storedFile: "source.png", mediaType: "image/png");
        harness.Contents.Add(image);
        harness.Storage.Put("source.png", [1, 2, 3, 4]);
        Assert.True((await harness.Service.StartSessionAsync(AdminActor, Input([image.Id.ToString()]), CancellationToken.None)).Succeeded);
        var copied = harness.Sessions.Active!.PresentationItems[0].MediaFileName!;
        Assert.True(harness.Storage.Contains(copied));

        var ended = await harness.Service.EndSessionAsync(AdminActor, CancellationToken.None);

        Assert.True(ended.Succeeded);
        Assert.False(harness.Storage.Contains(copied));
        Assert.True(harness.Storage.Contains("source.png"));
        Assert.Equal(2, harness.Notifier.SessionSnapshots.Count);
        Assert.Null(harness.Notifier.SessionSnapshots[^1]);
    }

    [Fact]
    public async Task Join_DuringConcurrentEnd_DoesNotLeaveOpenParticipationOnEndedSession()
    {
        var harness = new Harness();
        var active = TrainingSession.Start("Aktif oturum", null, ["forklift"], [], Now);
        harness.Sessions.Active = active;
        harness.Sessions.EndActiveWhenParticipationAdded = true;

        var result = await harness.Service.JoinAsync(ParticipantActor("Ayşe Yılmaz"), CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal("session_not_found", result.Error!.Code);
        Assert.False(active.IsActive);
        Assert.Empty(harness.Sessions.Participations);
        Assert.Empty(harness.Notifier.ParticipantPushes);
    }

    private sealed class FixedClock : TimeProvider
    {
        private DateTimeOffset _now;

        public FixedClock(DateTimeOffset now) => _now = now;

        public void Set(DateTimeOffset now) => _now = now;

        public override DateTimeOffset GetUtcNow() => _now;
    }

    private sealed class FakeTrainingNotifier : ITrainingNotifier
    {
        public List<TrainingSessionSnapshot?> SessionSnapshots { get; } = [];

        public List<IReadOnlyList<TrainingParticipantView>> ParticipantPushes { get; } = [];

        public Task PublishSessionChangedAsync(TrainingSessionSnapshot? active, CancellationToken cancellationToken)
        {
            SessionSnapshots.Add(active);
            return Task.CompletedTask;
        }

        public Task PublishParticipantsChangedAsync(
            IReadOnlyList<TrainingParticipantView> participants,
            CancellationToken cancellationToken)
        {
            ParticipantPushes.Add(participants);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeTrainingSessionRepository : ITrainingSessionRepository
    {
        private TrainingSession? _pending;

        public TrainingSession? Active { get; set; }

        public List<TrainingParticipation> Participations { get; } = [];

        public int SaveCalls { get; private set; }

        public bool ThrowConflictOnSave { get; set; }

        public bool EndActiveWhenParticipationAdded { get; set; }

        public Task<TrainingSession?> FindActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Active is { IsActive: true } ? Active : null);

        public Task<TrainingSession?> FindLastEndedAsync(CancellationToken cancellationToken) =>
            Task.FromResult<TrainingSession?>(null);

        public Task<TrainingSession?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Active is not null && Active.Id == id ? Active : null);

        public Task<IReadOnlyList<TrainingParticipation>> ListParticipationsAsync(
            Guid sessionId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TrainingParticipation>>(
                Participations.Where(entry => entry.SessionId == sessionId).ToList());

        public Task<TrainingParticipation?> FindParticipationAsync(
            Guid sessionId,
            Guid userId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Participations.FirstOrDefault(entry => entry.SessionId == sessionId && entry.UserId == userId));

        public Task<(TrainingSession Session, TrainingParticipation Participation)?> FindLastEndedForUserAsync(
            Guid userId,
            CancellationToken cancellationToken) =>
            Task.FromResult<(TrainingSession, TrainingParticipation)?>(null);

        public void AddSession(TrainingSession session) => _pending = session;

        public Task<TrainingParticipation?> TryJoinActiveSessionAsync(
            TrainingParticipation participation,
            CancellationToken cancellationToken)
        {
            if (EndActiveWhenParticipationAdded)
            {
                Active?.End(Now.AddSeconds(1));
            }

            if (Active is not { IsActive: true } || Active.Id != participation.SessionId)
            {
                return Task.FromResult<TrainingParticipation?>(null);
            }

            Participations.Add(participation);
            return Task.FromResult<TrainingParticipation?>(participation);
        }

        public async Task<(TrainingSession Session, IReadOnlyList<TrainingParticipation> Participations)?> EndActiveSessionAsync(
            DateTimeOffset endedAtUtc,
            CancellationToken cancellationToken)
        {
            if (Active is not { IsActive: true })
            {
                return null;
            }

            var participations = Participations
                .Where(entry => entry.SessionId == Active.Id)
                .ToList();
            foreach (var participation in participations)
            {
                participation.Close(endedAtUtc);
            }

            Active.End(endedAtUtc);
            await SaveChangesAsync(cancellationToken);
            return (Active, participations);
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveCalls += 1;
            if (ThrowConflictOnSave)
            {
                _pending = null;
                throw new SignageConflictException("Çakışma.", new InvalidOperationException());
            }

            if (_pending is not null)
            {
                Active = _pending;
                _pending = null;
            }

            return Task.CompletedTask;
        }
    }

    private sealed class FakeSignageContentRepository : ISignageContentRepository
    {
        private readonly Dictionary<Guid, SignageContent> _contents = [];

        public Task<IReadOnlyList<SignageContent>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SignageContent>>(_contents.Values.ToList());

        public Task<IReadOnlyList<SignageContent>> ListActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SignageContent>>(_contents.Values.Where(c => c.IsActive).ToList());

        public Task<SignageContent?> FindAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(_contents.GetValueOrDefault(id));

        public Task<int> GetMaxSortOrderAsync(CancellationToken cancellationToken) =>
            Task.FromResult(_contents.Count);

        public void Add(SignageContent content) => _contents[content.Id] = content;

        public void Remove(SignageContent content) => _contents.Remove(content.Id);

        public Task ReorderAsync(IReadOnlyList<SignageContent> orderedContents, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeContentFileStorage : IContentFileStorage
    {
        private readonly Dictionary<string, byte[]> _files = [];
        private int _counter;

        public List<string> SavedFiles { get; } = [];

        public int? ThrowOnSaveNumber { get; set; }

        public void Put(string fileName, byte[] content) => _files[fileName] = content;

        public bool Contains(string fileName) => _files.ContainsKey(fileName);

        public int CountFiles() => _files.Count;

        public Task<string> SaveAsync(Stream content, string extension, CancellationToken cancellationToken)
        {
            _counter += 1;
            if (_counter == ThrowOnSaveNumber)
            {
                throw new OperationCanceledException();
            }

            var name = $"copy-{_counter}{extension}";
            using var buffer = new MemoryStream();
            content.CopyTo(buffer);
            _files[name] = buffer.ToArray();
            SavedFiles.Add(name);
            return Task.FromResult(name);
        }

        public Stream? OpenRead(string fileName) =>
            _files.TryGetValue(fileName, out var bytes) ? new MemoryStream(bytes, writable: false) : null;

        public void Delete(string fileName) => _files.Remove(fileName);
    }
}
