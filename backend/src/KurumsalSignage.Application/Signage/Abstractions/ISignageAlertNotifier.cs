namespace KurumsalSignage.Application.Signage.Abstractions;

/// <summary>
/// Aktif uyarı değişikliklerinin açık ekranlara anlık yayını (spec 0007 R-3). Application katmanı
/// bu soyutlama üzerinden konuşur; taşıma katmanı (SignalR) API'dedir.
/// </summary>
public interface ISignageAlertNotifier
{
    /// <summary>Aktif uyarıyı (veya kaldırıldıysa null) tüm bağlı ekranlara yayınlar.</summary>
    Task PublishAsync(SignageScreenAlert? alert, CancellationToken cancellationToken);
}
