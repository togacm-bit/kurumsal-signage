using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.Application.Signage.Abstractions;

/// <summary>Ekran isteğinin hava durumunu okuduğu önbellek portu (spec 0004 R-2).</summary>
public interface IWeatherReader
{
    WeatherReading? GetCurrent();
}
