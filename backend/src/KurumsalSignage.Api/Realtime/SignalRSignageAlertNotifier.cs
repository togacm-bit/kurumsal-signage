using KurumsalSignage.Application.Signage;
using KurumsalSignage.Application.Signage.Abstractions;
using Microsoft.AspNetCore.SignalR;

namespace KurumsalSignage.Api.Realtime;

/// <summary>Aktif uyarı değişikliklerini SignalR hub'ı üzerinden tüm bağlı ekranlara yayınlar.</summary>
public sealed class SignalRSignageAlertNotifier : ISignageAlertNotifier
{
    public const string AlertChangedEvent = "AlertChanged";

    private readonly IHubContext<SignageAlertHub> _hubContext;

    public SignalRSignageAlertNotifier(IHubContext<SignageAlertHub> hubContext) => _hubContext = hubContext;

    public Task PublishAsync(SignageScreenAlert? alert, CancellationToken cancellationToken) =>
        _hubContext.Clients.All.SendAsync(AlertChangedEvent, alert, cancellationToken);
}
