using KurumsalSignage.Application.Signage.Abstractions;
using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.Infrastructure.Weather;

/// <summary>
/// Son başarılı hava durumu okumasını bellekte tutar (spec 0004 R-2, R-5). Yaşı 2 saatten
/// küçükse okumayı döner; bayat veri widget'ın gizlenmesi için `null` olur.
/// </summary>
public sealed class WeatherCache : IWeatherReader
{
    private sealed record Snapshot(WeatherReading Reading, DateTimeOffset FetchedAtUtc);

    private readonly TimeProvider _timeProvider;
    private volatile Snapshot? _snapshot;

    public WeatherCache(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public void Update(WeatherReading reading, DateTimeOffset fetchedAtUtc)
    {
        _snapshot = new Snapshot(reading, fetchedAtUtc);
    }

    public void Clear()
    {
        _snapshot = null;
    }

    public WeatherReading? GetCurrent()
    {
        var snapshot = _snapshot;
        if (snapshot is null)
        {
            return null;
        }

        return WeatherFormatting.IsFresh(snapshot.FetchedAtUtc, _timeProvider.GetUtcNow())
            ? snapshot.Reading
            : null;
    }
}
