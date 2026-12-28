using KurumsalSignage.Application.Audit;
using KurumsalSignage.Application.Audit.Abstractions;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Application.Training.Abstractions;
using KurumsalSignage.Domain.Audit;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Training;

namespace KurumsalSignage.Application.Training;

/// <summary>
/// Canlı eğitim toplantı medya kanalı (spec 0035): kanal açma/kapatma, söz istekleri, rol/oturum/
/// rıza kontrolleri, kısa ömürlü LiveKit jetonları, kalıcı temizlik outbox'ı ve denetim kayıtları.
/// </summary>
public sealed class TrainingMediaService : ITrainingMediaLifecycle, IConsentChangeObserver
{
    private readonly ITrainingSessionRepository _repository;
    private readonly ITrainingNotifier _notifier;
    private readonly IAuditLogRepository _audit;
    private readonly IConsentStatusReader _consents;
    private readonly ITrainingMediaServer _server;
    private readonly TrainingMediaCleanupProcessor _processor;
    private readonly TimeProvider _clock;

    public TrainingMediaService(
        ITrainingSessionRepository repository,
        ITrainingNotifier notifier,
        IAuditLogRepository audit,
        IConsentStatusReader consents,
        ITrainingMediaServer server,
        TrainingMediaCleanupProcessor processor,
        TimeProvider clock)
    {
        _repository = repository;
        _notifier = notifier;
        _audit = audit;
        _consents = consents;
        _server = server;
        _processor = processor;
        _clock = clock;
    }

    private DateTimeOffset Now() => _clock.GetUtcNow().ToUniversalTime();

    public async Task<ServiceResult<TrainingMediaCurrentView>> GetCurrentAsync(
        TrainingActor actor,
        CancellationToken cancellationToken)
    {
        var active = await _repository.FindActiveAsync(cancellationToken);
        if (active is null)
        {
            return ServiceResult<TrainingMediaCurrentView>.Success(
                new TrainingMediaCurrentView(
                    null,
                    false,
                    _server.IsAvailable,
                    false,
                    false,
                    TrainingMediaKinds.None,
                    [],
                    [],
                    new TrainingMediaConsentView(false, false)));
        }

        var floor = await _repository.ListFloorAsync(active.Id, cancellationToken);
        var canManage = RolePermissions.Has(actor.Role, Permission.ManageTraining);
        var consents = await ConsentsOfAsync(actor.UserId, actor.Role, cancellationToken);

        if (canManage)
        {
            var pending = floor
                .Where(entry => entry.State == TrainingFloorState.Pending)
                .Select(entry => new TrainingMediaPersonView(entry.UserId, entry.DisplayName))
                .ToList();
            var granted = floor
                .Where(entry => entry.IsGranted)
                .Select(entry => new TrainingMediaPersonView(entry.UserId, entry.DisplayName))
                .ToList();
            return ServiceResult<TrainingMediaCurrentView>.Success(
                new TrainingMediaCurrentView(
                    active.Id,
                    active.MediaChannelOpen,
                    _server.IsAvailable,
                    true,
                    false,
                    TrainingMediaKinds.None,
                    pending,
                    granted,
                    consents));
        }

        if (actor.Role == UserRole.Participant)
        {
            var participation = await _repository.FindParticipationAsync(active.Id, actor.UserId, cancellationToken);
            var joined = participation is not null && participation.IsOpen;
            var mine = joined ? floor.FirstOrDefault(entry => entry.UserId == actor.UserId) : null;
            var status = mine is null
                ? TrainingMediaKinds.None
                : mine.IsGranted ? TrainingMediaKinds.Granted : TrainingMediaKinds.Pending;
            return ServiceResult<TrainingMediaCurrentView>.Success(
                new TrainingMediaCurrentView(
                    active.Id,
                    active.MediaChannelOpen,
                    _server.IsAvailable,
                    false,
                    joined,
                    status,
                    [],
                    [],
                    consents));
        }

        return ServiceResult<TrainingMediaCurrentView>.Success(
            new TrainingMediaCurrentView(
                active.Id,
                active.MediaChannelOpen,
                _server.IsAvailable,
                false,
                false,
                TrainingMediaKinds.None,
                [],
                [],
                new TrainingMediaConsentView(false, false)));
    }

    public async Task<ServiceResult<TrainingMediaCurrentView>> OpenChannelAsync(
        TrainingActor actor,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actor.Role, Permission.ManageTraining))
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.Forbidden());
        }

        var active = await _repository.FindActiveAsync(cancellationToken);
        if (active is null)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.NoActiveSession());
        }

        if (!active.MediaChannelOpen)
        {
            if (!_server.IsAvailable)
            {
                return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.MediaUnavailable());
            }

            active.OpenMediaChannel();
            if (!await TrySaveAsync(cancellationToken))
            {
                return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.OperationConflict());
            }

            await AuditAsync(actor, AuditLogEntry.TrainingMediaChannelOpen, active.Id, Now(), cancellationToken);
            await _notifier.PublishMediaChangedAsync(cancellationToken);
        }

        return await GetCurrentAsync(actor, cancellationToken);
    }

    public async Task<ServiceResult<TrainingMediaCurrentView>> CloseChannelAsync(
        TrainingActor actor,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actor.Role, Permission.ManageTraining))
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.Forbidden());
        }

        var active = await _repository.FindActiveAsync(cancellationToken);
        if (active is null)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.NoActiveSession());
        }

        if (active.MediaChannelOpen)
        {
            var floor = await _repository.ListFloorAsync(active.Id, cancellationToken);
            var rooms = new List<string> { TrainingMediaRooms.Main(active.Id) };
            foreach (var entry in floor.Where(entry => entry.IsGranted && entry.GrantId is not null))
            {
                rooms.Add(TrainingMediaRooms.Floor(active.Id, entry.UserId, entry.GrantId!.Value));
            }

            foreach (var room in rooms)
            {
                if (!await _server.DeleteRoomAsync(room, cancellationToken))
                {
                    return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.MediaUnavailable());
                }
            }

            foreach (var entry in floor)
            {
                _repository.RemoveFloor(entry);
            }

            active.CloseMediaChannel();
            if (!await TrySaveAsync(cancellationToken))
            {
                return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.OperationConflict());
            }

            await AuditAsync(actor, AuditLogEntry.TrainingMediaChannelClose, active.Id, Now(), cancellationToken);
            await _notifier.PublishMediaChangedAsync(cancellationToken);
        }

        return await GetCurrentAsync(actor, cancellationToken);
    }

    public async Task<ServiceResult<TrainingMediaCurrentView>> RequestFloorAsync(
        TrainingActor actor,
        CancellationToken cancellationToken)
    {
        if (actor.Role != UserRole.Participant)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.Forbidden());
        }

        var active = await _repository.FindActiveAsync(cancellationToken);
        if (active is null)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.NoActiveSession());
        }

        if (!active.MediaChannelOpen)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.ChannelClosed());
        }

        var participation = await _repository.FindParticipationAsync(active.Id, actor.UserId, cancellationToken);
        if (participation is null || !participation.IsOpen)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.NotJoined());
        }

        var existing = await _repository.FindFloorAsync(active.Id, actor.UserId, cancellationToken);
        if (existing is null)
        {
            _repository.AddFloor(TrainingFloorParticipant.Request(active.Id, actor.UserId, actor.DisplayName, Now()));
            if (!await TrySaveAsync(cancellationToken))
            {
                return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.OperationConflict());
            }

            await _notifier.PublishMediaChangedAsync(cancellationToken);
        }

        return await GetCurrentAsync(actor, cancellationToken);
    }

    public async Task<ServiceResult<TrainingMediaCurrentView>> WithdrawFloorAsync(
        TrainingActor actor,
        CancellationToken cancellationToken)
    {
        if (actor.Role != UserRole.Participant)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.Forbidden());
        }

        var active = await _repository.FindActiveAsync(cancellationToken);
        if (active is null)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.NoActiveSession());
        }

        if (!active.MediaChannelOpen)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.ChannelClosed());
        }

        var participation = await _repository.FindParticipationAsync(active.Id, actor.UserId, cancellationToken);
        if (participation is null || !participation.IsOpen)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.NotJoined());
        }

        var floor = await _repository.FindFloorAsync(active.Id, actor.UserId, cancellationToken);
        if (floor is not null)
        {
            if (floor.IsGranted && floor.GrantId is not null)
            {
                var removed = await _server.RemoveParticipantAsync(
                    TrainingMediaRooms.Floor(active.Id, actor.UserId, floor.GrantId.Value),
                    TrainingMediaRooms.Identity(actor.UserId),
                    cancellationToken);
                if (!removed)
                {
                    return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.MediaUnavailable());
                }
            }

            _repository.RemoveFloor(floor);
            if (!await TrySaveAsync(cancellationToken))
            {
                return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.OperationConflict());
            }

            await _notifier.PublishMediaChangedAsync(cancellationToken);
        }

        return await GetCurrentAsync(actor, cancellationToken);
    }

    public async Task<ServiceResult<TrainingMediaCurrentView>> GrantFloorAsync(
        TrainingActor actor,
        Guid targetUserId,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actor.Role, Permission.ManageTraining))
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.Forbidden());
        }

        if (targetUserId == Guid.Empty)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.InvalidRequest());
        }

        var active = await _repository.FindActiveAsync(cancellationToken);
        if (active is null)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.NoActiveSession());
        }

        if (!active.MediaChannelOpen)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.ChannelClosed());
        }

        var participation = await _repository.FindParticipationAsync(active.Id, targetUserId, cancellationToken);
        if (participation is null || !participation.IsOpen)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.FloorRequestNotFound());
        }

        var floor = await _repository.FindFloorAsync(active.Id, targetUserId, cancellationToken);
        if (floor is null || floor.State != TrainingFloorState.Pending)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.FloorRequestNotFound());
        }

        floor.Grant(Now());
        if (!await TrySaveAsync(cancellationToken))
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.OperationConflict());
        }

        await AuditAsync(actor, AuditLogEntry.TrainingFloorGrant, active.Id, Now(), cancellationToken);
        await _notifier.PublishMediaChangedAsync(cancellationToken);
        return await GetCurrentAsync(actor, cancellationToken);
    }

    public async Task<ServiceResult<TrainingMediaCurrentView>> RevokeFloorAsync(
        TrainingActor actor,
        Guid targetUserId,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actor.Role, Permission.ManageTraining))
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.Forbidden());
        }

        if (targetUserId == Guid.Empty)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.InvalidRequest());
        }

        var active = await _repository.FindActiveAsync(cancellationToken);
        if (active is null)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.NoActiveSession());
        }

        if (!active.MediaChannelOpen)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.ChannelClosed());
        }

        var floor = await _repository.FindFloorAsync(active.Id, targetUserId, cancellationToken);
        if (floor is null || !floor.IsGranted || floor.GrantId is null)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.FloorNotGranted());
        }

        var removed = await _server.RemoveParticipantAsync(
            TrainingMediaRooms.Floor(active.Id, targetUserId, floor.GrantId.Value),
            TrainingMediaRooms.Identity(targetUserId),
            cancellationToken);
        if (!removed)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.MediaUnavailable());
        }

        _repository.RemoveFloor(floor);
        if (!await TrySaveAsync(cancellationToken))
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.OperationConflict());
        }

        await AuditAsync(actor, AuditLogEntry.TrainingFloorRevoke, active.Id, Now(), cancellationToken);
        await _notifier.PublishMediaChangedAsync(cancellationToken);
        return await GetCurrentAsync(actor, cancellationToken);
    }

    public async Task<ServiceResult<TrainingMediaCurrentView>> CheckConsentAsync(
        TrainingActor actor,
        string? mediaType,
        CancellationToken cancellationToken)
    {
        if (mediaType is not (ConsentLogEntry.TypeAudio or ConsentLogEntry.TypeVideo))
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.InvalidMediaType());
        }

        if (actor.Role == UserRole.Viewer)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.Forbidden());
        }

        var active = await _repository.FindActiveAsync(cancellationToken);
        if (active is null)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.NoActiveSession());
        }

        if (!active.MediaChannelOpen)
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.ChannelClosed());
        }

        if (actor.Role == UserRole.Participant)
        {
            var participation = await _repository.FindParticipationAsync(active.Id, actor.UserId, cancellationToken);
            if (participation is null || !participation.IsOpen)
            {
                return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.NotJoined());
            }

            var floor = await _repository.FindFloorAsync(active.Id, actor.UserId, cancellationToken);
            if (floor is null || !floor.IsGranted)
            {
                return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.FloorNotGranted());
            }
        }
        else if (!RolePermissions.Has(actor.Role, Permission.ManageTraining))
        {
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.Forbidden());
        }

        var status = await _consents.GetStatusAsync(actor.UserId, cancellationToken);
        var granted = mediaType == ConsentLogEntry.TypeAudio ? status.AudioGranted : status.VideoGranted;
        if (!granted)
        {
            await AuditAsync(actor, AuditLogEntry.TrainingMediaConsentBlocked, active.Id, Now(), cancellationToken);
            return ServiceResult<TrainingMediaCurrentView>.Failure(TrainingMediaErrors.ConsentRequired());
        }

        return await GetCurrentAsync(actor, cancellationToken);
    }

    public async Task<ServiceResult<TrainingMediaTokenView>> GetTokenAsync(
        TrainingActor actor,
        TrainingMediaTokenRequest request,
        CancellationToken cancellationToken)
    {
        if (!_server.IsAvailable)
        {
            return ServiceResult<TrainingMediaTokenView>.Failure(TrainingMediaErrors.MediaUnavailable());
        }

        var roomKind = request.Room;
        if (roomKind is not ("main" or "floor"))
        {
            return ServiceResult<TrainingMediaTokenView>.Failure(TrainingMediaErrors.InvalidRoom());
        }

        var active = await _repository.FindActiveAsync(cancellationToken);
        if (active is null)
        {
            return ServiceResult<TrainingMediaTokenView>.Failure(TrainingMediaErrors.NoActiveSession());
        }

        if (!active.MediaChannelOpen)
        {
            return ServiceResult<TrainingMediaTokenView>.Failure(TrainingMediaErrors.ChannelClosed());
        }

        var now = Now();
        var expires = now.AddSeconds(_server.TokenTtlSeconds);
        string room;
        string identity;
        string displayName;
        bool canPublish = false;
        bool canSubscribe = false;
        IReadOnlyList<string> sources = [];

        if (roomKind == "main")
        {
            room = TrainingMediaRooms.Main(active.Id);
            identity = TrainingMediaRooms.Identity(actor.UserId);
            displayName = actor.DisplayName;
            if (RolePermissions.Has(actor.Role, Permission.ManageTraining))
            {
                var status = await _consents.GetStatusAsync(actor.UserId, cancellationToken);
                var allowed = SourcesOf(status);
                canPublish = allowed.Count > 0;
                sources = allowed;
            }
            else if (actor.Role == UserRole.Participant)
            {
                var participation = await _repository.FindParticipationAsync(active.Id, actor.UserId, cancellationToken);
                if (participation is null || !participation.IsOpen)
                {
                    return ServiceResult<TrainingMediaTokenView>.Failure(TrainingMediaErrors.NotJoined());
                }

                canSubscribe = true;
            }
            else if (actor.Role == UserRole.Viewer)
            {
                canSubscribe = true;
            }
            else
            {
                return ServiceResult<TrainingMediaTokenView>.Failure(TrainingMediaErrors.Forbidden());
            }
        }
        else if (actor.Role == UserRole.Participant)
        {
            if (!string.IsNullOrWhiteSpace(request.ParticipantUserId)
                && (!Guid.TryParse(request.ParticipantUserId, out var requested) || requested != actor.UserId))
            {
                return ServiceResult<TrainingMediaTokenView>.Failure(TrainingMediaErrors.Forbidden());
            }

            var participation = await _repository.FindParticipationAsync(active.Id, actor.UserId, cancellationToken);
            if (participation is null || !participation.IsOpen)
            {
                return ServiceResult<TrainingMediaTokenView>.Failure(TrainingMediaErrors.NotJoined());
            }

            var floor = await _repository.FindFloorAsync(active.Id, actor.UserId, cancellationToken);
            if (floor is null || !floor.IsGranted || floor.GrantId is null)
            {
                return ServiceResult<TrainingMediaTokenView>.Failure(TrainingMediaErrors.FloorNotGranted());
            }

            var status = await _consents.GetStatusAsync(actor.UserId, cancellationToken);
            var allowed = SourcesOf(status);
            if (allowed.Count == 0)
            {
                await AuditAsync(actor, AuditLogEntry.TrainingMediaConsentBlocked, active.Id, now, cancellationToken);
                return ServiceResult<TrainingMediaTokenView>.Failure(TrainingMediaErrors.ConsentRequired());
            }

            room = TrainingMediaRooms.Floor(active.Id, actor.UserId, floor.GrantId.Value);
            identity = TrainingMediaRooms.Identity(actor.UserId);
            displayName = actor.DisplayName;
            canPublish = true;
            canSubscribe = false;
            sources = allowed;
        }
        else if (RolePermissions.Has(actor.Role, Permission.ManageTraining))
        {
            if (string.IsNullOrWhiteSpace(request.ParticipantUserId)
                || !Guid.TryParse(request.ParticipantUserId, out var targetUserId)
                || targetUserId == Guid.Empty)
            {
                return ServiceResult<TrainingMediaTokenView>.Failure(TrainingMediaErrors.InvalidRequest());
            }

            var participation = await _repository.FindParticipationAsync(active.Id, targetUserId, cancellationToken);
            var floor = await _repository.FindFloorAsync(active.Id, targetUserId, cancellationToken);
            if (participation is null || !participation.IsOpen || floor is null || !floor.IsGranted || floor.GrantId is null)
            {
                return ServiceResult<TrainingMediaTokenView>.Failure(TrainingMediaErrors.FloorNotGranted());
            }

            room = TrainingMediaRooms.Floor(active.Id, targetUserId, floor.GrantId.Value);
            // Aynı odada katılımcı user-{targetUserId} ile yayın yapar; eğitmen kendi kimliğiyle
            // bağlanmalıdır, aksi halde LiveKit DUPLICATE_IDENTITY ile katılımcıyı atar.
            identity = TrainingMediaRooms.Identity(actor.UserId);
            displayName = actor.DisplayName;
            canPublish = false;
            canSubscribe = true;
        }
        else
        {
            return ServiceResult<TrainingMediaTokenView>.Failure(TrainingMediaErrors.Forbidden());
        }

        var grant = new TrainingMediaTokenGrant(
            room,
            identity,
            displayName,
            canPublish,
            canSubscribe,
            sources,
            false,
            now,
            expires);
        var issued = _server.IssueToken(grant);
        return ServiceResult<TrainingMediaTokenView>.Success(
            new TrainingMediaTokenView(_server.Url, room, issued.Token, issued.ExpiresAtUtc));
    }

    public async Task PrepareParticipantLeftAsync(
        TrainingSession session,
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (!session.MediaChannelOpen)
        {
            return;
        }

        var now = Now();
        var floor = await _repository.FindFloorAsync(session.Id, userId, cancellationToken);
        if (floor is not null)
        {
            if (floor.IsGranted && floor.GrantId is not null)
            {
                _repository.AddCleanupJob(TrainingMediaCleanupJob.Create(
                    session.Id,
                    userId,
                    floor.GrantId,
                    TrainingMediaRooms.Floor(session.Id, userId, floor.GrantId.Value),
                    TrainingMediaRooms.Identity(userId),
                    TrainingMediaCleanupJob.KindRemoveParticipant,
                    now));
            }

            _repository.RemoveFloor(floor);
        }

        _repository.AddCleanupJob(TrainingMediaCleanupJob.Create(
            session.Id,
            userId,
            null,
            TrainingMediaRooms.Main(session.Id),
            TrainingMediaRooms.Identity(userId),
            TrainingMediaCleanupJob.KindRemoveParticipant,
            now));
    }

    public async Task AfterParticipantLeftAsync(Guid sessionId, Guid userId, CancellationToken cancellationToken)
    {
        try
        {
            await _notifier.PublishMediaChangedAsync(cancellationToken);
            await _processor.ProcessOnceAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
        }
    }

    public async Task<bool> PrepareSessionEndingAsync(TrainingSession session, CancellationToken cancellationToken)
    {
        var mediaWasOpen = session.MediaChannelOpen;
        var floor = await _repository.ListFloorAsync(session.Id, cancellationToken);
        var now = Now();
        if (mediaWasOpen || floor.Count > 0)
        {
            foreach (var entry in floor)
            {
                if (entry.IsGranted && entry.GrantId is not null)
                {
                    _repository.AddCleanupJob(TrainingMediaCleanupJob.Create(
                        session.Id,
                        entry.UserId,
                        entry.GrantId,
                        TrainingMediaRooms.Floor(session.Id, entry.UserId, entry.GrantId.Value),
                        TrainingMediaRooms.Identity(entry.UserId),
                        TrainingMediaCleanupJob.KindRemoveParticipant,
                        now));
                }

                _repository.RemoveFloor(entry);
            }

            _repository.AddCleanupJob(TrainingMediaCleanupJob.Create(
                session.Id,
                null,
                null,
                TrainingMediaRooms.Main(session.Id),
                null,
                TrainingMediaCleanupJob.KindDeleteRoom,
                now));
            session.CloseMediaChannel();
        }

        return mediaWasOpen;
    }

    public async Task AfterSessionEndedAsync(
        Guid sessionId,
        TrainingActor actor,
        bool mediaWasOpen,
        CancellationToken cancellationToken)
    {
        try
        {
            await _notifier.PublishMediaChangedAsync(cancellationToken);
            await _processor.ProcessOnceAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
        }

        if (mediaWasOpen)
        {
            await AuditAsync(actor, AuditLogEntry.TrainingMediaChannelClose, sessionId, Now(), cancellationToken);
        }
    }

    public async Task PrepareChangeAsync(
        Guid userId,
        UserRole role,
        string consentType,
        bool granted,
        CancellationToken cancellationToken)
    {
        if (granted)
        {
            return;
        }

        var active = await _repository.FindActiveAsync(cancellationToken);
        if (active is null || !active.MediaChannelOpen)
        {
            return;
        }

        var now = Now();
        if (RolePermissions.Has(role, Permission.ManageTraining))
        {
            _repository.AddCleanupJob(TrainingMediaCleanupJob.Create(
                active.Id,
                userId,
                null,
                TrainingMediaRooms.Main(active.Id),
                TrainingMediaRooms.Identity(userId),
                TrainingMediaCleanupJob.KindRevokePublish,
                now));
            return;
        }

        if (role == UserRole.Participant)
        {
            var floor = await _repository.FindFloorAsync(active.Id, userId, cancellationToken);
            if (floor is not null && floor.IsGranted && floor.GrantId is not null)
            {
                _repository.AddCleanupJob(TrainingMediaCleanupJob.Create(
                    active.Id,
                    userId,
                    floor.GrantId,
                    TrainingMediaRooms.Floor(active.Id, userId, floor.GrantId.Value),
                    TrainingMediaRooms.Identity(userId),
                    TrainingMediaCleanupJob.KindRevokePublish,
                    now));
            }
        }
    }

    public async Task OnCommittedAsync(
        Guid userId,
        UserRole role,
        string consentType,
        bool granted,
        CancellationToken cancellationToken)
    {
        var active = await _repository.FindActiveAsync(cancellationToken);
        if (active is null || !active.MediaChannelOpen)
        {
            return;
        }

        try
        {
            await _notifier.PublishMediaChangedAsync(cancellationToken);
            if (!granted)
            {
                await _processor.ProcessOnceAsync(cancellationToken);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
        }
    }

    private async Task<TrainingMediaConsentView> ConsentsOfAsync(
        Guid userId,
        UserRole role,
        CancellationToken cancellationToken)
    {
        if (role is not (UserRole.Admin or UserRole.SafetySpecialist or UserRole.Participant))
        {
            return new TrainingMediaConsentView(false, false);
        }

        var status = await _consents.GetStatusAsync(userId, cancellationToken);
        return new TrainingMediaConsentView(status.AudioGranted, status.VideoGranted);
    }

    private static IReadOnlyList<string> SourcesOf(ConsentStatus status)
    {
        var sources = new List<string>(2);
        if (status.VideoGranted)
        {
            sources.Add(TrainingMediaSources.Camera);
        }

        if (status.AudioGranted)
        {
            sources.Add(TrainingMediaSources.Microphone);
        }

        return sources;
    }

    private async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _repository.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (SignageConflictException)
        {
            return false;
        }
    }

    private Task AuditAsync(
        TrainingActor actor,
        string action,
        Guid sessionId,
        DateTimeOffset occurredAtUtc,
        CancellationToken cancellationToken) =>
        _audit.AppendAsync(
            AuditLogEntry.Create(
                actor.UserId,
                action,
                AuditLogEntry.TrainingSessionEntityType,
                sessionId,
                occurredAtUtc),
            cancellationToken);
}
