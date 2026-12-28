using KurumsalSignage.Application.Signage;
using KurumsalSignage.Application.Signage.Abstractions;

namespace KurumsalSignage.IntegrationTests.Fixtures;

/// <summary>Deterministik sahte geocoding sağlayıcısı: sorguları kaydeder, handler sonucunu döner.</summary>
public sealed class TestGeocodingProvider : IGeocodingProvider
{
    private readonly object _gate = new();
    private readonly List<string> _queries = new();
    private Func<string, IReadOnlyList<WeatherGeocodingResult>?>? _handler;

    public IReadOnlyList<string> Queries
    {
        get
        {
            lock (_gate)
            {
                return _queries.ToList();
            }
        }
    }

    public void SetHandler(Func<string, IReadOnlyList<WeatherGeocodingResult>?> handler)
    {
        lock (_gate)
        {
            _handler = handler;
        }
    }

    public Task<IReadOnlyList<WeatherGeocodingResult>?> SearchAsync(
        string query,
        CancellationToken cancellationToken)
    {
        Func<string, IReadOnlyList<WeatherGeocodingResult>?>? handler;
        lock (_gate)
        {
            _queries.Add(query);
            handler = _handler;
        }

        return Task.FromResult(handler?.Invoke(query));
    }
}
