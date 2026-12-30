using KurumsalSignage.Domain.Training;

namespace KurumsalSignage.Application.Training.Abstractions;

/// <summary>
/// Eğitim oturumu yaşam döngüsünün medya kancaları (spec 0035): ayrılma/bitişte temizlik işleri
/// durum değişimiyle aynı SaveChanges içinde yazılır; sonrasında anlık LiveKit temizliği denenir.
/// </summary>
public interface ITrainingMediaLifecycle
{
    Task PrepareParticipantLeftAsync(TrainingSession session, Guid userId, CancellationToken cancellationToken);

    Task AfterParticipantLeftAsync(Guid sessionId, Guid userId, CancellationToken cancellationToken);

    Task<bool> PrepareSessionEndingAsync(TrainingSession session, CancellationToken cancellationToken);

    Task AfterSessionEndedAsync(Guid sessionId, TrainingActor actor, bool mediaWasOpen, CancellationToken cancellationToken);
}
