using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Application.Signage.Abstractions;
using KurumsalSignage.Application.Training.Abstractions;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Signage;
using KurumsalSignage.Domain.Training;

namespace KurumsalSignage.Application.Training;

/// <summary>
/// Canlı eğitim oturumu yönetimi, katılım, canlı izleme ve sunum (spec 0009; spec 0018). Yetki
/// kapıları servis düzeyinde zorlanır: oturum yönetimi ve sunum ilerletme
/// <see cref="Permission.ManageTraining"/> (Admin, SafetySpecialist), katılım uçları yalnız
/// <see cref="UserRole.Participant"/> rolü içindir. Sunum içeriği yalnız yetkili REST
/// yanıtlarında taşınır; SignalR <c>SessionChanged</c> olayı içeriksiz sinyaldir.
/// </summary>
public sealed class TrainingService
{
    private const int MaxWriteAttempts = 5;

    private readonly ITrainingSessionRepository _repository;
    private readonly ITrainingNotifier _notifier;
    private readonly ISignageContentRepository _contentRepository;
    private readonly IContentFileStorage _storage;
    private readonly TimeProvider _clock;
    private readonly ITrainingMediaLifecycle _mediaLifecycle;

    public TrainingService(
        ITrainingSessionRepository repository,
        ITrainingNotifier notifier,
        ISignageContentRepository contentRepository,
        IContentFileStorage storage,
        TimeProvider clock,
        ITrainingMediaLifecycle mediaLifecycle)
    {
        _repository = repository;
        _notifier = notifier;
        _contentRepository = contentRepository;
        _storage = storage;
        _clock = clock;
        _mediaLifecycle = mediaLifecycle;
    }

    public ServiceResult<IReadOnlyList<TrainingEquipmentView>> GetEquipment(UserRole actorRole)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageTraining))
        {
            return ServiceResult<IReadOnlyList<TrainingEquipmentView>>.Failure(TrainingErrors.Forbidden());
        }

        return ServiceResult<IReadOnlyList<TrainingEquipmentView>>.Success(EquipmentViews());
    }

    public async Task<ServiceResult<TrainingCurrentResponse>> GetTrainerCurrentAsync(
        TrainingActor actor,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actor.Role, Permission.ManageTraining))
        {
            return ServiceResult<TrainingCurrentResponse>.Failure(TrainingErrors.Forbidden());
        }

        var active = await _repository.FindActiveAsync(cancellationToken);
        if (active is not null)
        {
            var participations = await _repository.ListParticipationsAsync(active.Id, cancellationToken);
            return ServiceResult<TrainingCurrentResponse>.Success(
                new TrainingCurrentResponse(
                    ToActiveView(active, LiveParticipants(participations), ToPresentationView(active)),
                    null));
        }

        var lastEnded = await _repository.FindLastEndedAsync(cancellationToken);
        if (lastEnded is null)
        {
            return ServiceResult<TrainingCurrentResponse>.Success(new TrainingCurrentResponse(null, null));
        }

        var lastParticipations = await _repository.ListParticipationsAsync(lastEnded.Id, cancellationToken);
        var now = _clock.GetUtcNow().ToUniversalTime();
        return ServiceResult<TrainingCurrentResponse>.Success(
            new TrainingCurrentResponse(null, ToSummary(lastEnded, lastParticipations, now)));
    }

    public async Task<ServiceResult<TrainingParticipantCurrentResponse>> GetParticipantCurrentAsync(
        TrainingActor actor,
        CancellationToken cancellationToken)
    {
        if (actor.Role != UserRole.Participant)
        {
            return ServiceResult<TrainingParticipantCurrentResponse>.Failure(TrainingErrors.Forbidden());
        }

        var active = await _repository.FindActiveAsync(cancellationToken);
        if (active is not null)
        {
            var mine = await _repository.FindParticipationAsync(active.Id, actor.UserId, cancellationToken);
            var joined = mine is not null && mine.IsOpen;
            var activeView = new TrainingParticipantActiveSessionView(
                active.Id,
                active.Title,
                active.Description,
                EquipmentViews(active),
                active.StartedAtUtc,
                joined ? ToPresentationView(active) : null);
            return ServiceResult<TrainingParticipantCurrentResponse>.Success(
                new TrainingParticipantCurrentResponse(
                    activeView,
                    mine is null ? null : ToMyParticipation(mine),
                    null));
        }

        var last = await _repository.FindLastEndedForUserAsync(actor.UserId, cancellationToken);
        if (last is null)
        {
            return ServiceResult<TrainingParticipantCurrentResponse>.Success(
                new TrainingParticipantCurrentResponse(null, null, null));
        }

        var (session, participation) = last.Value;
        var finished = new TrainingMyFinishedView(
            session.Id,
            session.Title,
            participation.JoinedAtUtc,
            participation.LeftAtUtc,
            participation.DurationSeconds(session.EndedAtUtc ?? _clock.GetUtcNow()));
        return ServiceResult<TrainingParticipantCurrentResponse>.Success(
            new TrainingParticipantCurrentResponse(null, null, finished));
    }

    public async Task<ServiceResult<TrainingSessionView>> StartSessionAsync(
        TrainingActor actor,
        TrainingSessionInput input,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actor.Role, Permission.ManageTraining))
        {
            return ServiceResult<TrainingSessionView>.Failure(TrainingErrors.Forbidden());
        }

        var title = (input.Title ?? string.Empty).Trim();
        if (title.Length == 0)
        {
            return ServiceResult<TrainingSessionView>.Failure(TrainingErrors.TitleRequired());
        }

        if (title.Length > TrainingSession.TitleMaxLength)
        {
            return ServiceResult<TrainingSessionView>.Failure(TrainingErrors.TitleTooLong());
        }

        var description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();
        if (description is not null && description.Length > TrainingSession.DescriptionMaxLength)
        {
            return ServiceResult<TrainingSessionView>.Failure(TrainingErrors.DescriptionTooLong());
        }

        var rawEquipment = input.EquipmentIds;
        if (rawEquipment is null || rawEquipment.Count == 0)
        {
            return ServiceResult<TrainingSessionView>.Failure(TrainingErrors.EquipmentRequired());
        }

        if (rawEquipment.Any(string.IsNullOrWhiteSpace))
        {
            return ServiceResult<TrainingSessionView>.Failure(TrainingErrors.EquipmentInvalid());
        }

        var equipmentIds = rawEquipment
            .Select(id => id.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (equipmentIds.Any(id => !TrainingEquipmentCatalog.IsKnown(id)))
        {
            return ServiceResult<TrainingSessionView>.Failure(TrainingErrors.EquipmentInvalid());
        }

        // İçerik seçimi doğrulaması kopyalamadan önce: geçersiz/pasif/yinelenen/50+ Türkçe hatayla reddedilir.
        var (contents, contentError) = await ResolvePresentationAsync(input.ContentIds, cancellationToken);
        if (contentError is not null)
        {
            return ServiceResult<TrainingSessionView>.Failure(contentError);
        }

        // Aktif oturum kontrolü kopyalamadan önce (gereksiz dosya yazımını önler).
        var existingActive = await _repository.FindActiveAsync(cancellationToken);
        if (existingActive is not null)
        {
            return ServiceResult<TrainingSessionView>.Failure(TrainingErrors.AlreadyActive());
        }

        // Tek seferlik medya kopyalama (plan 0018 A-9): hata/çakışma/aktiflik durumunda kopyalananlar silinir.
        var (seeds, copiedFiles, copyError) = await CopyPresentationMediaAsync(contents!, cancellationToken);
        if (copyError is not null)
        {
            return ServiceResult<TrainingSessionView>.Failure(copyError);
        }

        try
        {
            for (var attempt = 1; attempt <= MaxWriteAttempts; attempt++)
            {
                try
                {
                    var active = await _repository.FindActiveAsync(cancellationToken);
                    if (active is not null)
                    {
                        DeleteCopiedFiles(copiedFiles);
                        return ServiceResult<TrainingSessionView>.Failure(TrainingErrors.AlreadyActive());
                    }

                    var now = _clock.GetUtcNow().ToUniversalTime();
                    var session = TrainingSession.Start(title, description, equipmentIds, seeds, now);
                    _repository.AddSession(session);
                    await _repository.SaveChangesAsync(cancellationToken);
                    await _notifier.PublishSessionChangedAsync(ToSnapshot(session), cancellationToken);
                    return ServiceResult<TrainingSessionView>.Success(
                        ToActiveView(session, [], ToPresentationView(session)));
                }
                catch (SignageConflictException)
                {
                    if (attempt == MaxWriteAttempts)
                    {
                        DeleteCopiedFiles(copiedFiles);
                        return ServiceResult<TrainingSessionView>.Failure(TrainingErrors.OperationConflict());
                    }
                }
            }

            DeleteCopiedFiles(copiedFiles);
            return ServiceResult<TrainingSessionView>.Failure(TrainingErrors.OperationConflict());
        }
        catch
        {
            DeleteCopiedFiles(copiedFiles);
            throw;
        }
    }

    public async Task<ServiceResult<TrainingSessionView>> MoveNextAsync(
        TrainingActor actor,
        CancellationToken cancellationToken) =>
        await MovePresentationAsync(actor, moveNext: true, cancellationToken);

    public async Task<ServiceResult<TrainingSessionView>> MovePreviousAsync(
        TrainingActor actor,
        CancellationToken cancellationToken) =>
        await MovePresentationAsync(actor, moveNext: false, cancellationToken);

    private async Task<ServiceResult<TrainingSessionView>> MovePresentationAsync(
        TrainingActor actor,
        bool moveNext,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actor.Role, Permission.ManageTraining))
        {
            return ServiceResult<TrainingSessionView>.Failure(TrainingErrors.Forbidden());
        }

        var active = await _repository.FindActiveAsync(cancellationToken);
        if (active is null || active.CurrentPresentationPosition is null)
        {
            return ServiceResult<TrainingSessionView>.Failure(TrainingErrors.PresentationUnavailable());
        }

        // Sınırda komut etkisizdir: kaydetme ve yayın yapılmaz (plan 0018 A-9, I-2).
        var moved = moveNext ? active.MoveNext() : active.MovePrevious();
        if (moved)
        {
            try
            {
                await _repository.SaveChangesAsync(cancellationToken);
            }
            catch (SignageConflictException)
            {
                return ServiceResult<TrainingSessionView>.Failure(TrainingErrors.PresentationConflict());
            }

            await _notifier.PublishSessionChangedAsync(ToSnapshot(active), cancellationToken);
        }

        var participations = await _repository.ListParticipationsAsync(active.Id, cancellationToken);
        return ServiceResult<TrainingSessionView>.Success(
            ToActiveView(active, LiveParticipants(participations), ToPresentationView(active)));
    }

    public async Task<ServiceResult<ContentFileDownload>> OpenPresentationFileAsync(
        TrainingActor actor,
        Guid sessionId,
        int position,
        CancellationToken cancellationToken)
    {
        // Yetki, varlık sızıntısını önlemek için önce rol/katılım üzerinden değerlendirilir.
        var mayManage = RolePermissions.Has(actor.Role, Permission.ManageTraining);
        if (!mayManage)
        {
            if (actor.Role == UserRole.Viewer)
            {
                // Görüntüleyici signage ekranındaki sunumu dosyasıyla birlikte gösterir.
            }
            else if (actor.Role == UserRole.Participant)
            {
                var active = await _repository.FindActiveAsync(cancellationToken);
                if (active is null || active.Id != sessionId)
                {
                    return ServiceResult<ContentFileDownload>.Failure(TrainingErrors.PresentationNotFound());
                }

                var participation = await _repository.FindParticipationAsync(sessionId, actor.UserId, cancellationToken);
                if (participation is null || !participation.IsOpen)
                {
                    return ServiceResult<ContentFileDownload>.Failure(TrainingErrors.Forbidden());
                }

                // Katılımcı yalnız o anki sunum içeriğinin dosyasını açabilir.
                if (active.CurrentPresentationPosition != position)
                {
                    return ServiceResult<ContentFileDownload>.Failure(TrainingErrors.Forbidden());
                }
            }
            else
            {
                return ServiceResult<ContentFileDownload>.Failure(TrainingErrors.Forbidden());
            }
        }

        var session = await _repository.FindByIdAsync(sessionId, cancellationToken);
        if (session is null || !session.IsActive)
        {
            return ServiceResult<ContentFileDownload>.Failure(TrainingErrors.PresentationNotFound());
        }

        var item = session.PresentationItems.FirstOrDefault(entry => entry.Position == position);
        if (item?.MediaFileName is null || item.MediaContentType is null)
        {
            return ServiceResult<ContentFileDownload>.Failure(TrainingErrors.PresentationNotFound());
        }

        var stream = _storage.OpenRead(item.MediaFileName);
        if (stream is null)
        {
            return ServiceResult<ContentFileDownload>.Failure(TrainingErrors.PresentationNotFound());
        }

        return ServiceResult<ContentFileDownload>.Success(
            new ContentFileDownload(stream, item.MediaContentType, item.MediaSizeBytes ?? 0));
    }

    public async Task<ServiceResult<TrainingSessionSummary>> EndSessionAsync(
        TrainingActor actor,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actor.Role, Permission.ManageTraining))
        {
            return ServiceResult<TrainingSessionSummary>.Failure(TrainingErrors.Forbidden());
        }

        for (var attempt = 1; attempt <= MaxWriteAttempts; attempt++)
        {
            try
            {
                var active = await _repository.FindActiveAsync(cancellationToken);
                if (active is null)
                {
                    return ServiceResult<TrainingSessionSummary>.Failure(TrainingErrors.NoActiveSession());
                }

                var now = _clock.GetUtcNow().ToUniversalTime();
                var participations = await _repository.ListParticipationsAsync(active.Id, cancellationToken);
                var mediaWasOpen = await _mediaLifecycle.PrepareSessionEndingAsync(active, cancellationToken);
                foreach (var participation in participations)
                {
                    participation.Close(now);
                }

                active.End(now);
                await _repository.SaveChangesAsync(cancellationToken);
                foreach (var item in active.PresentationItems)
                {
                    if (item.MediaFileName is not null)
                    {
                        TryDeleteStoredFile(item.MediaFileName);
                    }
                }

                var summary = ToSummary(active, participations, now);
                await _notifier.PublishSessionChangedAsync(null, cancellationToken);
                await _notifier.PublishParticipantsChangedAsync([], cancellationToken);
                await _mediaLifecycle.AfterSessionEndedAsync(active.Id, actor, mediaWasOpen, cancellationToken);
                return ServiceResult<TrainingSessionSummary>.Success(summary);
            }
            catch (SignageConflictException)
            {
                if (attempt == MaxWriteAttempts)
                {
                    return ServiceResult<TrainingSessionSummary>.Failure(TrainingErrors.OperationConflict());
                }
            }
        }

        return ServiceResult<TrainingSessionSummary>.Failure(TrainingErrors.OperationConflict());
    }

    public async Task<ServiceResult<TrainingMyParticipationView>> JoinAsync(
        TrainingActor actor,
        CancellationToken cancellationToken)
    {
        if (actor.Role != UserRole.Participant)
        {
            return ServiceResult<TrainingMyParticipationView>.Failure(TrainingErrors.Forbidden());
        }

        for (var attempt = 1; attempt <= MaxWriteAttempts; attempt++)
        {
            try
            {
                var active = await _repository.FindActiveAsync(cancellationToken);
                if (active is null)
                {
                    return ServiceResult<TrainingMyParticipationView>.Failure(TrainingErrors.NoActiveSession());
                }

                var existing = await _repository.FindParticipationAsync(active.Id, actor.UserId, cancellationToken);
                if (existing is not null)
                {
                    return ServiceResult<TrainingMyParticipationView>.Failure(TrainingErrors.AlreadyJoined());
                }

                var now = _clock.GetUtcNow().ToUniversalTime();
                var participation = TrainingParticipation.Create(active.Id, actor.UserId, actor.DisplayName, now);
                _repository.AddParticipation(participation);
                await _repository.SaveChangesAsync(cancellationToken);

                var participations = await _repository.ListParticipationsAsync(active.Id, cancellationToken);
                await _notifier.PublishParticipantsChangedAsync(LiveParticipants(participations), cancellationToken);
                return ServiceResult<TrainingMyParticipationView>.Success(ToMyParticipation(participation));
            }
            catch (SignageConflictException)
            {
                if (attempt == MaxWriteAttempts)
                {
                    return ServiceResult<TrainingMyParticipationView>.Failure(TrainingErrors.OperationConflict());
                }
            }
        }

        return ServiceResult<TrainingMyParticipationView>.Failure(TrainingErrors.OperationConflict());
    }

    public async Task<ServiceResult<TrainingMyParticipationView>> LeaveAsync(
        TrainingActor actor,
        CancellationToken cancellationToken)
    {
        if (actor.Role != UserRole.Participant)
        {
            return ServiceResult<TrainingMyParticipationView>.Failure(TrainingErrors.Forbidden());
        }

        for (var attempt = 1; attempt <= MaxWriteAttempts; attempt++)
        {
            try
            {
                var active = await _repository.FindActiveAsync(cancellationToken);
                if (active is null)
                {
                    return ServiceResult<TrainingMyParticipationView>.Failure(TrainingErrors.NoActiveSession());
                }

                var participation = await _repository.FindParticipationAsync(active.Id, actor.UserId, cancellationToken);
                if (participation is null || !participation.IsOpen)
                {
                    return ServiceResult<TrainingMyParticipationView>.Failure(TrainingErrors.NotJoined());
                }

                var now = _clock.GetUtcNow().ToUniversalTime();
                participation.Leave(now);
                await _mediaLifecycle.PrepareParticipantLeftAsync(active, actor.UserId, cancellationToken);
                await _repository.SaveChangesAsync(cancellationToken);

                var participations = await _repository.ListParticipationsAsync(active.Id, cancellationToken);
                await _notifier.PublishParticipantsChangedAsync(LiveParticipants(participations), cancellationToken);
                await _mediaLifecycle.AfterParticipantLeftAsync(active.Id, actor.UserId, cancellationToken);
                return ServiceResult<TrainingMyParticipationView>.Success(ToMyParticipation(participation));
            }
            catch (SignageConflictException)
            {
                if (attempt == MaxWriteAttempts)
                {
                    return ServiceResult<TrainingMyParticipationView>.Failure(TrainingErrors.OperationConflict());
                }
            }
        }

        return ServiceResult<TrainingMyParticipationView>.Failure(TrainingErrors.OperationConflict());
    }

    private async Task<(List<SignageContent>? Contents, ServiceError? Error)> ResolvePresentationAsync(
        IReadOnlyList<string>? rawContentIds,
        CancellationToken cancellationToken)
    {
        if (rawContentIds is null || rawContentIds.Count == 0)
        {
            return ([], null);
        }

        if (rawContentIds.Count > TrainingSession.MaxPresentationItems)
        {
            return (null, TrainingErrors.PresentationLimit());
        }

        var ids = new List<Guid>(rawContentIds.Count);
        var seen = new HashSet<Guid>();
        foreach (var raw in rawContentIds)
        {
            if (string.IsNullOrWhiteSpace(raw)
                || !Guid.TryParse(raw.Trim(), out var id)
                || id == Guid.Empty)
            {
                return (null, TrainingErrors.PresentationInvalid());
            }

            if (!seen.Add(id))
            {
                return (null, TrainingErrors.PresentationDuplicate());
            }

            ids.Add(id);
        }

        var contents = new List<SignageContent>(ids.Count);
        foreach (var id in ids)
        {
            var content = await _contentRepository.FindAsync(id, cancellationToken);
            if (content is null || !content.IsActive)
            {
                return (null, TrainingErrors.PresentationContentUnavailable());
            }

            contents.Add(content);
        }

        return (contents, null);
    }

    private async Task<(List<TrainingPresentationSeed> Seeds, List<string> CopiedFiles, ServiceError? Error)>
        CopyPresentationMediaAsync(
            IReadOnlyList<SignageContent> contents,
            CancellationToken cancellationToken)
    {
        var seeds = new List<TrainingPresentationSeed>(contents.Count);
        var copied = new List<string>();
        try
        {
            foreach (var content in contents)
            {
                string? copiedName = null;
                if (content.MediaFileName is not null)
                {
                    try
                    {
                        var source = _storage.OpenRead(content.MediaFileName);
                        if (source is null)
                        {
                            DeleteCopiedFiles(copied);
                            return ([], [], TrainingErrors.PresentationMediaCopyFailed());
                        }

                        await using (source)
                        {
                            var extension = SignageContentRules.ExtensionForMime(content.MediaContentType ?? string.Empty);
                            copiedName = await _storage.SaveAsync(source, extension, cancellationToken);
                        }
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                        DeleteCopiedFiles(copied);
                        return ([], [], TrainingErrors.PresentationMediaCopyFailed());
                    }

                    copied.Add(copiedName);
                }

                seeds.Add(new TrainingPresentationSeed(
                    content.Id,
                    content.Type,
                    content.Title,
                    content.Body,
                    content.Url,
                    copiedName,
                    copiedName is null ? null : content.MediaContentType,
                    copiedName is null ? null : content.MediaSizeBytes));
            }
        }
        catch
        {
            // Beklenmeyen istisna (ör. istek iptali) yarım kopyaları bırakmaz (inceleme L-1).
            DeleteCopiedFiles(copied);
            throw;
        }

        return (seeds, copied, null);
    }

    private void DeleteCopiedFiles(IEnumerable<string> copiedFiles)
    {
        foreach (var fileName in copiedFiles)
        {
            TryDeleteStoredFile(fileName);
        }
    }

    private void TryDeleteStoredFile(string fileName)
    {
        try
        {
            _storage.Delete(fileName);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static IReadOnlyList<TrainingEquipmentView> EquipmentViews()
    {
        var views = new List<TrainingEquipmentView>(TrainingEquipmentCatalog.All.Count);
        foreach (var equipment in TrainingEquipmentCatalog.All)
        {
            views.Add(new TrainingEquipmentView(equipment.Id, equipment.Name));
        }

        return views;
    }

    private static IReadOnlyList<TrainingEquipmentView> EquipmentViews(TrainingSession session)
    {
        var views = new List<TrainingEquipmentView>();
        foreach (var equipmentId in session.EquipmentIds)
        {
            var equipment = TrainingEquipmentCatalog.Find(equipmentId);
            if (equipment is not null)
            {
                views.Add(new TrainingEquipmentView(equipment.Id, equipment.Name));
            }
        }

        return views;
    }

    private static IReadOnlyList<TrainingParticipantView> LiveParticipants(
        IEnumerable<TrainingParticipation> participations) =>
        participations
            .Where(participation => participation.IsOpen)
            .OrderBy(participation => participation.JoinedAtUtc)
            .ThenBy(participation => participation.DisplayName, StringComparer.Ordinal)
            .Select(participation => new TrainingParticipantView(
                participation.DisplayName,
                participation.JoinedAtUtc,
                null,
                null))
            .ToList();

    private static IReadOnlyList<TrainingParticipantView> SummaryParticipants(
        IEnumerable<TrainingParticipation> participations,
        DateTimeOffset nowUtc) =>
        participations
            .OrderBy(participation => participation.JoinedAtUtc)
            .ThenBy(participation => participation.DisplayName, StringComparer.Ordinal)
            .Select(participation => new TrainingParticipantView(
                participation.DisplayName,
                participation.JoinedAtUtc,
                participation.LeftAtUtc,
                participation.DurationSeconds(nowUtc)))
            .ToList();

    private static TrainingSessionView ToActiveView(
        TrainingSession session,
        IReadOnlyList<TrainingParticipantView> participants,
        TrainingPresentationView? presentation) =>
        new(
            session.Id,
            session.Title,
            session.Description,
            EquipmentViews(session),
            session.StartedAtUtc,
            participants,
            presentation);

    private static TrainingPresentationView? ToPresentationView(TrainingSession session)
    {
        if (session.CurrentPresentationPosition is not { } position
            || session.CurrentPresentationItem is not { } item)
        {
            return null;
        }

        return new TrainingPresentationView(
            item.Position,
            session.PresentationItems.Count,
            item.Type,
            item.Title,
            item.Body,
            item.Url,
            item.MediaFileName is null
                ? null
                : TrainingPresentationUrls.File(session.Id, item.Position));
    }

    private static TrainingSessionSummary ToSummary(
        TrainingSession session,
        IEnumerable<TrainingParticipation> participations,
        DateTimeOffset nowUtc) =>
        new(
            session.Id,
            session.Title,
            session.Description,
            EquipmentViews(session),
            session.StartedAtUtc,
            session.EndedAtUtc ?? nowUtc,
            SummaryParticipants(participations, session.EndedAtUtc ?? nowUtc));

    private static TrainingSessionSnapshot ToSnapshot(TrainingSession session) =>
        new(
            session.Id,
            session.Title,
            session.Description,
            session.EquipmentIds,
            session.StartedAtUtc,
            session.CurrentPresentationPosition,
            session.PresentationItems.Count == 0 ? null : session.PresentationItems.Count);

    private static TrainingMyParticipationView ToMyParticipation(TrainingParticipation participation) =>
        new(
            participation.SessionId,
            participation.JoinedAtUtc,
            participation.LeftAtUtc,
            participation.IsOpen);
}
