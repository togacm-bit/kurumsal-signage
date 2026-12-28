using KurumsalSignage.Application.Signage;
using KurumsalSignage.Application.Signage.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace KurumsalSignage.Infrastructure.Weather;

/// <summary>
/// Geçerli hava durumu konumunu çözer (spec 0034): kayıtlı yönetici konumu varsa o, yoksa ortam
/// değişkeniyle verilen yedek konum. Veritabanı okunamazsa null döner ve uyarı loglar.
/// </summary>
public sealed class WeatherLocationResolver : IWeatherLocationResolver
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly WeatherOptions _options;
    private readonly ILogger<WeatherLocationResolver> _logger;

    public WeatherLocationResolver(
        IServiceScopeFactory scopeFactory,
        WeatherOptions options,
        ILogger<WeatherLocationResolver> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
    }

    public async Task<WeatherCoordinates?> GetCurrentAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<ISafetyCounterRepository>();
            var settings = await repository.FindSettingsAsync(cancellationToken);
            if (settings?.WeatherLocationName is not null
                && settings.WeatherLatitude is not null
                && settings.WeatherLongitude is not null)
            {
                return new WeatherCoordinates(settings.WeatherLatitude.Value, settings.WeatherLongitude.Value);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Hava durumu konumu veritabanından okunamadı.");
            return null;
        }

        return _options.Location;
    }
}
