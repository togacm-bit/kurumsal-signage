namespace KurumsalSignage.Application.Signage.Abstractions;

/// <summary>
/// Geçerli hava durumu konumunu çözer (spec 0034): kayıtlı yönetici konumu varsa o, yoksa
/// ortam değişkeniyle verilen yedek konum; ikisi de yoksa <c>null</c>.
/// </summary>
public interface IWeatherLocationResolver
{
    Task<WeatherCoordinates?> GetCurrentAsync(CancellationToken cancellationToken);
}
