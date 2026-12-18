using KurumsalSignage.Domain.Training;

namespace KurumsalSignage.Application.Training.Abstractions;

public interface ITrainingSessionRepository
{
    Task<TrainingSession?> FindActiveAsync(CancellationToken cancellationToken);

    Task<TrainingSession?> FindLastEndedAsync(CancellationToken cancellationToken);

    Task<TrainingSession?> FindByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<TrainingParticipation>> ListParticipationsAsync(
        Guid sessionId,
        CancellationToken cancellationToken);

    Task<TrainingParticipation?> FindParticipationAsync(
        Guid sessionId,
        Guid userId,
        CancellationToken cancellationToken);

    Task<(TrainingSession Session, TrainingParticipation Participation)?> FindLastEndedForUserAsync(
        Guid userId,
        CancellationToken cancellationToken);

    void AddSession(TrainingSession session);

    void AddParticipation(TrainingParticipation participation);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
