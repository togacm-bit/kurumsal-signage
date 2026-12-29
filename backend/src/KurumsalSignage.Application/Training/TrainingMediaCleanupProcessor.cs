using KurumsalSignage.Application.Audit;
using KurumsalSignage.Application.Training.Abstractions;
using KurumsalSignage.Domain.Training;

namespace KurumsalSignage.Application.Training;

/// <summary>
/// Kalıcı medya temizlik outbox'ını işler (spec 0035): her işten önce güncel DB durumunu doğrular,
/// bayat işleri (yeni grant / yeniden katılım) uygulamadan siler; hatada deneme sayacını artırır.
/// </summary>
public sealed class TrainingMediaCleanupProcessor
{
    private const int BatchSize = 20;

    // Aynı süreçte eşzamanlı iki temizlik turu (hosted worker + doğrudan çağıran) aynı outbox
    // satırlarını işleyip EF eşzamanlılık çakışması üretmesin; turlar sırayla çalışır.
    private static readonly SemaphoreSlim RunGate = new(1, 1);

    private readonly ITrainingSessionRepository _repository;
    private readonly IConsentStatusReader _consents;
    private readonly ITrainingMediaServer _server;
    private readonly TimeProvider _clock;

    public TrainingMediaCleanupProcessor(
        ITrainingSessionRepository repository,
        IConsentStatusReader consents,
        ITrainingMediaServer server,
        TimeProvider clock)
    {
        _repository = repository;
        _consents = consents;
        _server = server;
        _clock = clock;
    }

    public async Task<int> ProcessOnceAsync(CancellationToken cancellationToken)
    {
        await RunGate.WaitAsync(cancellationToken);
        try
        {
            return await ProcessBatchAsync(cancellationToken);
        }
        finally
        {
            RunGate.Release();
        }
    }

    private async Task<int> ProcessBatchAsync(CancellationToken cancellationToken)
    {
        var jobs = await _repository.ListCleanupJobsAsync(BatchSize, cancellationToken);
        if (jobs.Count == 0)
        {
            return 0;
        }

        var now = _clock.GetUtcNow().ToUniversalTime();
        var active = await _repository.FindActiveAsync(cancellationToken);
        var activeSessionId = active?.Id;
        var activeChannelOpen = active is not null && active.MediaChannelOpen;
        var handled = 0;
        var changed = false;
        foreach (var job in jobs)
        {
            if (!job.IsDue(now))
            {
                continue;
            }

            bool success;
            try
            {
                success = await ProcessJobAsync(job, activeSessionId, activeChannelOpen, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                success = false;
            }

            if (success)
            {
                _repository.RemoveCleanupJob(job);
            }
            else
            {
                job.IncrementAttempts();
            }

            changed = true;
            handled += 1;
        }

        if (changed)
        {
            await _repository.SaveChangesAsync(cancellationToken);
        }

        return handled;
    }

    private async Task<bool> ProcessJobAsync(
        TrainingMediaCleanupJob job,
        Guid? activeSessionId,
        bool activeChannelOpen,
        CancellationToken cancellationToken)
    {
        var sessionActive = activeSessionId is not null && activeSessionId == job.SessionId && activeChannelOpen;

        switch (job.Kind)
        {
            case TrainingMediaCleanupJob.KindDeleteRoom:
                if (sessionActive)
                {
                    return true;
                }

                return await _server.DeleteRoomAsync(job.RoomName, cancellationToken);

            case TrainingMediaCleanupJob.KindRemoveParticipant:
                if (job.UserId is not { } removeUserId || string.IsNullOrWhiteSpace(job.Identity))
                {
                    return true;
                }

                if (job.RoomName == TrainingMediaRooms.Main(job.SessionId))
                {
                    if (sessionActive)
                    {
                        var participation = await _repository.FindParticipationAsync(job.SessionId, removeUserId, cancellationToken);
                        if (participation is not null && participation.IsOpen)
                        {
                            return true;
                        }
                    }

                    return await _server.RemoveParticipantAsync(job.RoomName, job.Identity, cancellationToken);
                }

                if (sessionActive && job.GrantId is { } removeGrant)
                {
                    var floor = await _repository.FindFloorAsync(job.SessionId, removeUserId, cancellationToken);
                    if (floor is not null && floor.IsGranted && floor.GrantId != removeGrant)
                    {
                        return true;
                    }
                }

                return await _server.RemoveParticipantAsync(job.RoomName, job.Identity, cancellationToken);

            case TrainingMediaCleanupJob.KindRevokePublish:
                if (!sessionActive || job.UserId is not { } revokeUserId || string.IsNullOrWhiteSpace(job.Identity))
                {
                    return true;
                }

                if (job.RoomName != TrainingMediaRooms.Main(job.SessionId))
                {
                    if (job.GrantId is not { } revokeGrant)
                    {
                        return true;
                    }

                    var floor = await _repository.FindFloorAsync(job.SessionId, revokeUserId, cancellationToken);
                    if (floor is null || !floor.IsGranted || floor.GrantId != revokeGrant)
                    {
                        return true;
                    }
                }

                var status = await _consents.GetStatusAsync(revokeUserId, cancellationToken);
                var sources = new List<string>(2);
                if (status.VideoGranted)
                {
                    sources.Add(TrainingMediaSources.Camera);
                }

                if (status.AudioGranted)
                {
                    sources.Add(TrainingMediaSources.Microphone);
                }

                return await _server.UpdateParticipantAsync(
                    job.RoomName,
                    job.Identity,
                    sources.Count > 0,
                    false,
                    sources,
                    cancellationToken);

            default:
                return true;
        }
    }
}
