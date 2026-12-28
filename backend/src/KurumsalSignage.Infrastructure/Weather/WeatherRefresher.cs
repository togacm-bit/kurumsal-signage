using KurumsalSignage.Application.Signage.Abstractions;
using Microsoft.Extensions.Logging;

namespace KurumsalSignage.Infrastructure.Weather;

/// <summary>
/// Tek hava durumu çekimi (spec 0004 R-2, R-5; 0034 konum seçimi): konumu her çağrıda çözer,
/// başarıda önbelleği günceller; başarısızlıkta son başarılı okumayı korur ve uyarı loglar.
/// Konum değişiminde önbellek temizlenir ve nesil (generation) artırılır; eski konumla başlamış
/// geç çekimler önbelleğe yazılmaz. Döngüyü öldürmez; yalnız çağıranın iptali yayılır.
/// </summary>
public sealed class WeatherRefresher : IWeatherRefreshTrigger
{
    private readonly IWeatherProvider _provider;
    private readonly IWeatherLocationResolver _locationResolver;
    private readonly WeatherCache _cache;
    private readonly ISignageScreenNotifier _screenNotifier;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<WeatherRefresher> _logger;
    private readonly object _sync = new();
    private long _generation;

    public WeatherRefresher(
        IWeatherProvider provider,
        IWeatherLocationResolver locationResolver,
        WeatherCache cache,
        ISignageScreenNotifier screenNotifier,
        TimeProvider timeProvider,
        ILogger<WeatherRefresher> logger)
    {
        _provider = provider;
        _locationResolver = locationResolver;
        _cache = cache;
        _screenNotifier = screenNotifier;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public void ClearCache()
    {
        lock (_sync)
        {
            _generation++;
            _cache.Clear();
        }
    }

    public void StartLocationChangeRefresh()
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await RefreshOnceAsync(CancellationToken.None);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Konum değişimi sonrası hava durumu yenilemesi başarısız.");
            }
        });
    }

    public async Task RefreshOnceAsync(CancellationToken cancellationToken)
    {
        long generation;
        lock (_sync)
        {
            generation = _generation;
        }

        try
        {
            var location = await _locationResolver.GetCurrentAsync(cancellationToken);
            if (location is null)
            {
                _logger.LogWarning("Hava durumu konumu yok; çekim atlandı.");
                return;
            }

            var reading = await _provider.FetchCurrentAsync(location, cancellationToken);
            if (reading is null)
            {
                _logger.LogWarning("Hava durumu alınamadı; son başarılı önbellek korunuyor.");
                return;
            }

            lock (_sync)
            {
                if (_generation != generation)
                {
                    _logger.LogInformation("Konum değişti; eski konumun hava durumu okuması atıldı.");
                    return;
                }

                _cache.Update(reading, _timeProvider.GetUtcNow());
            }

            await _screenNotifier.PublishChangedAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Hava durumu çekimi başarısız; son başarılı önbellek korunuyor.");
        }
    }
}
