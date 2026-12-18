using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Application.Training.Abstractions;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Training;

namespace KurumsalSignage.Application.Training;

/// <summary>
/// Canlı eğitim oturumu yönetimi, katılım ve canlı izleme (spec 0009). Yetki kapıları servis
/// düzeyinde zorlanır: oturum yönetimi <see cref="Permission.ManageTraining"/> (Admin,
/// SafetySpecialist), katılım uçları yalnız <see cref="UserRole.Participant"/> rolü içindir.
/// </summary>
public sealed class TrainingService
{
    private const int MaxWriteAttempts = 5;

    private readonly ITrainingSessionRepository _repository;
    private readonly ITrainingNotifier _notifier;
    private readonly TimeProvider _clock;

    public TrainingService(
        ITrainingSessionRepository repository,
        ITrainingNotifier notifier,
        TimeProvider clock)
    {
        _repository = repository;
        _notifier = notifier;
        _clock = clock;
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
                new TrainingCurrentResponse(ToActiveView(active, LiveParticipants(participations)), null));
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
            var activeView = new TrainingParticipantActiveSessionView(
                active.Id,
                active.Title,
                active.Description,
                EquipmentViews(active),
                active.StartedAtUtc);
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

        for (var attempt = 1; attempt <= MaxWriteAttempts; attempt++)
        {
            try
            {
                var active = await _repository.FindActiveAsync(cancellationToken);
                if (active is not null)
                {
                    return ServiceResult<TrainingSessionView>.Failure(TrainingErrors.AlreadyActive());
                }

                var now = _clock.GetUtcNow().ToUniversalTime();
                var session = TrainingSession.Start(title, description, equipmentIds, now);
                _repository.AddSession(session);
                await _repository.SaveChangesAsync(cancellationToken);
                await _notifier.PublishSessionChangedAsync(ToSnapshot(session), cancellationToken);
                return ServiceResult<TrainingSessionView>.Success(ToActiveView(session, []));
            }
            catch (SignageConflictException)
            {
                if (attempt == MaxWriteAttempts)
                {
                    return ServiceResult<TrainingSessionView>.Failure(TrainingErrors.OperationConflict());
                }
            }
        }

        return ServiceResult<TrainingSessionView>.Failure(TrainingErrors.OperationConflict());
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
                foreach (var participation in participations)
                {
                    participation.Close(now);
                }

                active.End(now);
                await _repository.SaveChangesAsync(cancellationToken);
                var summary = ToSummary(active, participations, now);
                await _notifier.PublishSessionChangedAsync(null, cancellationToken);
                await _notifier.PublishParticipantsChangedAsync([], cancellationToken);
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
        IReadOnlyList<TrainingParticipantView> participants) =>
        new(
            session.Id,
            session.Title,
            session.Description,
            EquipmentViews(session),
            session.StartedAtUtc,
            participants);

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
            session.StartedAtUtc);

    private static TrainingMyParticipationView ToMyParticipation(TrainingParticipation participation) =>
        new(
            participation.SessionId,
            participation.JoinedAtUtc,
            participation.LeftAtUtc,
            participation.IsOpen);
}
