using KurumsalSignage.Infrastructure.Weather;
using Microsoft.Extensions.Logging;

namespace KurumsalSignage.Api.Startup;

/// <summary>
/// Hava durumu yenileme döngüsü (spec 0004 R-2): açılışta hemen, ardından her periyotta çeker.
/// Gecikme fonksiyonu dışarıdan verilir; testler gerçek 30 dakikayı beklemeden ilerleyebilir.
/// </summary>
public sealed class WeatherRefreshLoop
{
    private readonly WeatherOptions _options;
    private readonly WeatherRefresher _refresher;
    private readonly ILogger<WeatherRefreshLoop> _logger;

    public WeatherRefreshLoop(
        WeatherOptions options,
        WeatherRefresher refresher,
        ILogger<WeatherRefreshLoop> logger)
    {
        _options = options;
        _refresher = refresher;
        _logger = logger;
    }

    public async Task RunAsync(
        Func<TimeSpan, CancellationToken, Task> delay,
        CancellationToken cancellationToken)
    {
        if (!_options.IsEnabled)
        {
            _logger.LogWarning(
                "Hava durumu devre dışı: {Reason}",
                _options.ValidationError ?? "yapılandirma yok");
            return;
        }

        var period = TimeSpan.FromMinutes(_options.RefreshIntervalMinutes);
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await _refresher.RefreshOnceAsync(cancellationToken);
                await delay(period, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
        }
    }
}
