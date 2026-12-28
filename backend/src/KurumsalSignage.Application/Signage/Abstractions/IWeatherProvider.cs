using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.Application.Signage.Abstractions;

/// <summary>
/// Dış hava durumu servisi portu (spec 0004 R-2, R-5). Yalnız çağıranın iptali
/// (<paramref name="cancellationToken"/> iptal edilmişken gelen <see cref="OperationCanceledException"/>)
/// yayılır; HTTP hatası, zaman aşımı, bozuk JSON ve eksik alanlar <c>null</c> döner.
/// </summary>
public interface IWeatherProvider
{
    Task<WeatherReading?> FetchCurrentAsync(WeatherCoordinates coordinates, CancellationToken cancellationToken);
}
