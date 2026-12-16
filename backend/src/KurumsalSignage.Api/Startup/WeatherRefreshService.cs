using Microsoft.Extensions.Hosting;

namespace KurumsalSignage.Api.Startup;

/// <summary>Sunucu açılışında ve her periyotta hava durumu yenileyen hosted service (spec 0004 R-2).</summary>
public sealed class WeatherRefreshService : BackgroundService
{
    private readonly WeatherRefreshLoop _loop;

    public WeatherRefreshService(WeatherRefreshLoop loop)
    {
        _loop = loop;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        _loop.RunAsync((delay, cancellationToken) => Task.Delay(delay, cancellationToken), stoppingToken);
}
