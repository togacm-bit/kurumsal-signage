using System.Globalization;
using System.Text.Json;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Application.Signage.Abstractions;
using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.Infrastructure.Weather;

/// <summary>
/// Open-Meteo istemcisi (spec 0004 R-2, R-5, R-6). Dış HTTP yalnız burada, sunucu tarafında
/// yapılır; TV istemcileri dış ağa çıkmaz. 10 sn zaman aşımı dahil, çağıranın iptalinden
/// kaynaklanmayan tüm hatalar çekim hatası sayılır ve `null` döner.
/// </summary>
public sealed class OpenMeteoWeatherProvider : IWeatherProvider
{
    public const string ClientName = "weather";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly WeatherOptions _options;

    public OpenMeteoWeatherProvider(IHttpClientFactory httpClientFactory, WeatherOptions options)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
    }

    public async Task<WeatherReading?> FetchCurrentAsync(
        WeatherCoordinates coordinates,
        CancellationToken cancellationToken)
    {
        if (!_options.IsEnabled || _options.BaseAddress is null)
        {
            return null;
        }

        try
        {
            var client = _httpClientFactory.CreateClient(ClientName);
            var baseUri = _options.BaseAddress.AbsoluteUri;
            var separator = _options.BaseAddress.Query.Length == 0 ? '?' : '&';
            var url = FormattableString.Invariant(
                $"{baseUri}{separator}latitude={coordinates.Latitude}&longitude={coordinates.Longitude}&current=temperature_2m,weather_code,relative_humidity_2m,apparent_temperature,precipitation,wind_speed_10m,wind_direction_10m");

            using var response = await client.GetAsync(
                url,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            if (!document.RootElement.TryGetProperty("current", out var current)
                || current.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (!current.TryGetProperty("temperature_2m", out var temperatureElement)
                || temperatureElement.ValueKind != JsonValueKind.Number
                || !temperatureElement.TryGetDouble(out var temperature)
                || !double.IsFinite(temperature))
            {
                return null;
            }

            if (!current.TryGetProperty("weather_code", out var codeElement)
                || codeElement.ValueKind != JsonValueKind.Number
                || !codeElement.TryGetInt32(out var code))
            {
                return null;
            }

            return new WeatherReading(
                WeatherFormatting.Describe(code),
                WeatherFormatting.RoundCelsius(temperature),
                ApparentTemperatureC: ReadOptionalFinite(current, "apparent_temperature"),
                RelativeHumidityPercent: ReadOptionalFinite(current, "relative_humidity_2m"),
                WindSpeedKmh: ReadOptionalFinite(current, "wind_speed_10m"),
                WindDirectionDegrees: ReadOptionalFinite(current, "wind_direction_10m"),
                PrecipitationMm: ReadOptionalFinite(current, "precipitation"));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // HTTP hatası, 10 sn zaman aşımı, bozuk JSON, ağ/IO hatası: çekim hatası (spec R-5).
            return null;
        }
    }

    // İsteğe bağlı detay alanı sayı ve sonlu değilse null kalır; çekim başarısız sayılmaz (0015 R-5).
    private static double? ReadOptionalFinite(JsonElement current, string propertyName)
    {
        if (!current.TryGetProperty(propertyName, out var element)
            || element.ValueKind != JsonValueKind.Number
            || !element.TryGetDouble(out var value)
            || !double.IsFinite(value))
        {
            return null;
        }

        return value;
    }
}
