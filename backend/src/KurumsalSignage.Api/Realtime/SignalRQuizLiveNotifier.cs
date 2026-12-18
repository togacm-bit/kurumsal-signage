using KurumsalSignage.Application.Quiz;
using KurumsalSignage.Application.Quiz.Abstractions;
using Microsoft.AspNetCore.SignalR;

namespace KurumsalSignage.Api.Realtime;

/// <summary>
/// Canlı sınav görünümlerini rol bazlı SignalR gruplarına yayınlar: genel durum tüm kimlikli
/// bağlantılara, eğitmen dağılımı/özeti yalnız "quiz-trainers" grubuna, katılımcı görünümü yalnız
/// ilgili kullanıcının grubuna.
/// </summary>
public sealed class SignalRQuizLiveNotifier : IQuizLiveNotifier
{
    public const string PublicStateChangedEvent = "PublicStateChanged";

    public const string TrainerStateChangedEvent = "TrainerStateChanged";

    public const string ParticipantStateChangedEvent = "ParticipantStateChanged";

    private readonly IHubContext<QuizLiveHub> _hubContext;

    public SignalRQuizLiveNotifier(IHubContext<QuizLiveHub> hubContext) => _hubContext = hubContext;

    public Task PublishPublicAsync(QuizLivePublicView? active, CancellationToken cancellationToken) =>
        _hubContext.Clients.All.SendAsync(PublicStateChangedEvent, active, cancellationToken);

    public Task PublishTrainerAsync(QuizLiveTrainerView? active, CancellationToken cancellationToken) =>
        _hubContext.Clients
            .Group(QuizLiveHub.TrainerGroup)
            .SendAsync(TrainerStateChangedEvent, active, cancellationToken);

    public Task PublishParticipantAsync(
        Guid userId,
        QuizLiveParticipantView? view,
        CancellationToken cancellationToken) =>
        _hubContext.Clients
            .Group(QuizLiveHub.UserGroup(userId))
            .SendAsync(ParticipantStateChangedEvent, view, cancellationToken);
}
