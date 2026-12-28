using KurumsalSignage.Application.Training;

namespace KurumsalSignage.Application.Training.Abstractions;

/// <summary>
/// LiveKit medya sunucusu sınırı (spec 0035): jeton imzalama ve RoomService temizlik çağrıları.
/// Application katmanı LiveKit ayrıntılarını bilmez; testler sahte uygulama enjekte eder.
/// </summary>
public interface ITrainingMediaServer
{
    bool IsAvailable { get; }

    string Url { get; }

    int TokenTtlSeconds { get; }

    TrainingMediaToken IssueToken(TrainingMediaTokenGrant grant);

    Task<bool> UpdateParticipantAsync(
        string room,
        string identity,
        bool canPublish,
        bool canSubscribe,
        IReadOnlyList<string> canPublishSources,
        CancellationToken cancellationToken);

    Task<bool> RemoveParticipantAsync(string room, string identity, CancellationToken cancellationToken);

    Task<bool> DeleteRoomAsync(string room, CancellationToken cancellationToken);
}
