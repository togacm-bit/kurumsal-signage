using KurumsalSignage.Application.Signage;
using KurumsalSignage.Application.Signage.Abstractions;
using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.IntegrationTests.Fixtures;

/// <summary>
/// Deterministik sahte hava durumu sağlayıcısı: çağrı sayar; sıralı yanıt, istisna, askıda kalma
/// veya özel handler verebilir. Gerçek dış ağa çıkılmaz.
/// </summary>
public sealed class TestWeatherProvider : IWeatherProvider
{
    private readonly object _gate = new();
    private readonly Queue<Func<CancellationToken, Task<WeatherReading?>>> _queue = new();
    private Func<CancellationToken, Task<WeatherReading?>>? _default;
    private readonly List<WeatherCoordinates> _requests = new();
    private int _calls;

    public int CallCount => Volatile.Read(ref _calls);

    public IReadOnlyList<WeatherCoordinates> Requests
    {
        get
        {
            lock (_gate)
            {
                return _requests.ToList();
            }
        }
    }

    public void SetDefault(Func<CancellationToken, Task<WeatherReading?>> handler)
    {
        lock (_gate)
        {
            _default = handler;
        }
    }

    public void Enqueue(Func<CancellationToken, Task<WeatherReading?>> handler)
    {
        lock (_gate)
        {
            _queue.Enqueue(handler);
        }
    }

    public void Enqueue(WeatherReading? reading) =>
        Enqueue(_ => Task.FromResult(reading));

    public void EnqueueFailure(Exception exception) =>
        Enqueue(_ => Task.FromException<WeatherReading?>(exception));

    public Task<WeatherReading?> FetchCurrentAsync(
        WeatherCoordinates coordinates,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);

        Func<CancellationToken, Task<WeatherReading?>> handler;
        lock (_gate)
        {
            _requests.Add(coordinates);
            handler = _queue.Count > 0
                ? _queue.Dequeue()
                : _default ?? (_ => Task.FromResult<WeatherReading?>(null));
        }

        return handler(cancellationToken);
    }
}
