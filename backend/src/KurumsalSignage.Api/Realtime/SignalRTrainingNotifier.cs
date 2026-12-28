using KurumsalSignage.Application.Training;
using KurumsalSignage.Application.Training.Abstractions;
using Microsoft.AspNetCore.SignalR;

namespace KurumsalSignage.Api.Realtime;

/// <summary>Canlı eğitim oturumu ve katılımcı listesi olaylarını SignalR üzerinden yayınlar.</summary>
public sealed class SignalRTrainingNotifier : ITrainingNotifier
{
    public const string SessionChangedEvent = "SessionChanged";

    public const string ParticipantsChangedEvent = "ParticipantsChanged";

    public const string MediaChangedEvent = "MediaChanged";

    private readonly IHubContext<TrainingHub> _hubContext;

    public SignalRTrainingNotifier(IHubContext<TrainingHub> hubContext) => _hubContext = hubContext;

    public Task PublishSessionChangedAsync(TrainingSessionSnapshot? active, CancellationToken cancellationToken) =>
        _hubContext.Clients.All.SendAsync(SessionChangedEvent, active, cancellationToken);

    public Task PublishParticipantsChangedAsync(
        IReadOnlyList<TrainingParticipantView> participants,
        CancellationToken cancellationToken) =>
        _hubContext.Clients
            .Group(TrainingHub.TrainerGroup)
            .SendAsync(ParticipantsChangedEvent, participants, cancellationToken);

    public Task PublishMediaChangedAsync(CancellationToken cancellationToken) =>
        _hubContext.Clients.All.SendAsync(MediaChangedEvent, cancellationToken);
}
