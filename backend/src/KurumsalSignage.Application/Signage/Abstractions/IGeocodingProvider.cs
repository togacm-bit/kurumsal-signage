namespace KurumsalSignage.Application.Signage.Abstractions;

/// <summary>
/// Dış konum arama (geocoding) servisi portu (spec 0034). Yalnız çağıranın iptali yayılır;
/// HTTP hatası, zaman aşımı, bozuk JSON veya servis devre dışıysa <c>null</c> döner.
/// </summary>
public interface IGeocodingProvider
{
    Task<IReadOnlyList<WeatherGeocodingResult>?> SearchAsync(string query, CancellationToken cancellationToken);
}
