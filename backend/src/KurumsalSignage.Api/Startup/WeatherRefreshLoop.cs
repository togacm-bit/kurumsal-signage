using KurumsalSignage.Application.Health;
using KurumsalSignage.Infrastructure.Weather;
using Microsoft.Extensions.Logging;

namespace KurumsalSignage.Api.Startup;

/// <summary>
/// Hava durumu yenileme döngüsü (spec 0004 R-2; 0034 konum seçimi): veritabanı hazır olduktan
/// sonra açılışta hemen, ardından her periyotta çeker. Konum her turda çözülür; konum yoksa
/// çekim atlanır ve döngü yaşamaya devam eder. Gecikme fonksiyonu dışarıdan verilir; testler
/// gerçek 30 dakikayı beklemeden ilerleyebilir.
/// </summary>
public sealed class WeatherRefreshLoop
{
    public static readonly TimeSpan ReadyPollDelay = TimeSpan.FromMilliseconds(200);

    private readonly WeatherOptions _options;
    private readonly WeatherRefresher _refresher;
    private readonly DatabaseInitializationState _initializationState;
    private readonly ILogger<WeatherRefreshLoop> _logger;

    public WeatherRefreshLoop(
        WeatherOptions options,
        WeatherRefresher refresher,
        DatabaseInitializationState initializationState,
        ILogger<WeatherRefreshLoop> logger)
    {
        _options = options;
        _refresher = refresher;
        _initializationState = initializationState;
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
                _options.ValidationError ?? "yapilandirma yok");
            return;
        }

        if (!string.IsNullOrWhiteSpace(_options.ValidationError))
        {
            _logger.LogWarning("Hava durumu yapılandırma notu: {Reason}", _options.ValidationError);
        }

        var period = TimeSpan.FromMinutes(_options.RefreshIntervalMinutes);
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                while (!_initializationState.IsReady)
                {
                    await delay(ReadyPollDelay, cancellationToken);
                }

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
