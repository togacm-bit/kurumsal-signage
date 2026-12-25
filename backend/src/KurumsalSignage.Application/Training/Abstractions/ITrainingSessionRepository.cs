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

    /// <summary>
    /// Aktif oturum satırını kilitleyip katılımı ekler (B-11): oturum bu sırada bittiyse null döner;
    /// açık katılım satırı bitmiş oturuma eklenmez.
    /// </summary>
    Task<TrainingParticipation?> TryJoinActiveSessionAsync(
        TrainingParticipation participation,
        CancellationToken cancellationToken);

    /// <summary>
    /// Aktif oturumu kilitli transaction içinde bitirir, açık katılımları kapatır (B-11);
    /// aktif oturum yoksa null döner.
    /// </summary>
    Task<(TrainingSession Session, IReadOnlyList<TrainingParticipation> Participations)?> EndActiveSessionAsync(
        DateTimeOffset endedAtUtc,
        CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
