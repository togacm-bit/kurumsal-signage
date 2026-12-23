using KurumsalSignage.Application.Signage.Abstractions;
using Microsoft.AspNetCore.SignalR;

namespace KurumsalSignage.Api.Realtime;

/// <summary>
/// Ekran verisi değişti sinyalini <c>/hubs/signage</c> üzerinden tüm bağlı ekranlara yayınlar
/// (spec 0019 R-6): olay içeriksizdir, yük taşımaz. Yayın hatası kaydedilmiş mutasyonu bozmaz.
/// </summary>
public sealed class SignalRSignageScreenNotifier : ISignageScreenNotifier
{
    public const string ScreenChangedEvent = "ScreenChanged";

    private readonly IHubContext<SignageAlertHub> _hubContext;
    private readonly ILogger<SignalRSignageScreenNotifier> _logger;

    public SignalRSignageScreenNotifier(
        IHubContext<SignageAlertHub> hubContext,
        ILogger<SignalRSignageScreenNotifier> logger)
    {
        _hubContext = hubContext;
        _logger = logger;
    }

    public async Task PublishChangedAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _hubContext.Clients.All.SendAsync(ScreenChangedEvent, cancellationToken);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Ekran yenileme sinyali yayınlanamadı.");
        }
    }
}
