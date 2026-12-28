namespace KurumsalSignage.Application.Training.Abstractions;

/// <summary>
/// Canlı eğitim oturumu ve katılımcı listesi değişikliklerinin SignalR üzerinden yayını
/// (spec 0009 R-2, R-4, R-5). Oturum olayı tüm bağlı istemcilere, katılımcı listesi yalnız
/// sunucu tarafında eğitmen grubuna eklenen bağlantılara gider.
/// </summary>
public interface ITrainingNotifier
{
    Task PublishSessionChangedAsync(TrainingSessionSnapshot? active, CancellationToken cancellationToken);

    Task PublishParticipantsChangedAsync(
        IReadOnlyList<TrainingParticipantView> participants,
        CancellationToken cancellationToken);

    Task PublishMediaChangedAsync(CancellationToken cancellationToken);
}
