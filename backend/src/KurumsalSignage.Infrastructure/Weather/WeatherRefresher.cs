using KurumsalSignage.Application.Signage.Abstractions;
using Microsoft.Extensions.Logging;

namespace KurumsalSignage.Infrastructure.Weather;

/// <summary>
/// Tek hava durumu çekimi (spec 0004 R-2, R-5): başarıda önbelleği günceller; başarısızlıkta
/// son başarılı okumayı korur ve uyarı loglar. Döngüyü öldürmez; yalnız çağıranın iptali yayılır.
/// </summary>
public sealed class WeatherRefresher
{
    private readonly IWeatherProvider _provider;
    private readonly WeatherCache _cache;
    private readonly ISignageScreenNotifier _screenNotifier;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<WeatherRefresher> _logger;

    public WeatherRefresher(
        IWeatherProvider provider,
        WeatherCache cache,
        ISignageScreenNotifier screenNotifier,
        TimeProvider timeProvider,
        ILogger<WeatherRefresher> logger)
    {
        _provider = provider;
        _cache = cache;
        _screenNotifier = screenNotifier;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task RefreshOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            var reading = await _provider.FetchCurrentAsync(cancellationToken);
            if (reading is null)
            {
                _logger.LogWarning("Hava durumu alınamadı; son başarılı önbellek korunuyor.");
                return;
            }

            _cache.Update(reading, _timeProvider.GetUtcNow());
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
