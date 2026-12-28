using System.Globalization;
using System.Text.Json;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Application.Signage.Abstractions;

namespace KurumsalSignage.Infrastructure.Weather;

/// <summary>
/// Open-Meteo geocoding istemcisi (spec 0034). Dış HTTP yalnız sunucu tarafında yapılır;
/// 10 sn zaman aşımı dahil hatalar <c>null</c> döner. Sonuçlar en fazla 5 kayıt ve geçerli
/// koordinat aralığıyla sınırlanır.
/// </summary>
public sealed class OpenMeteoGeocodingProvider : IGeocodingProvider
{
    public const string ClientName = "weather-geocoding";
    public const int MaxResults = 5;

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly WeatherGeocodingOptions _options;

    public OpenMeteoGeocodingProvider(IHttpClientFactory httpClientFactory, WeatherGeocodingOptions options)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
    }

    public async Task<IReadOnlyList<WeatherGeocodingResult>?> SearchAsync(
        string query,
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
                $"{baseUri}{separator}name={Uri.EscapeDataString(query)}&count={MaxResults}&language=tr&format=json");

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
            if (!document.RootElement.TryGetProperty("results", out var results)
                || results.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var parsed = new List<WeatherGeocodingResult>();
            foreach (var item in results.EnumerateArray())
            {
                if (parsed.Count >= MaxResults)
                {
                    break;
                }

                if (item.ValueKind != JsonValueKind.Object
                    || !TryReadString(item, "name", out var name)
                    || !TryReadString(item, "country", out var country)
                    || !TryReadCoordinate(item, "latitude", out var latitude)
                    || !TryReadCoordinate(item, "longitude", out var longitude)
                    || latitude < -90 || latitude > 90
                    || longitude < -180 || longitude > 180)
                {
                    continue;
                }

                string? region = TryReadString(item, "admin1", out var regionValue) ? regionValue : null;
                parsed.Add(new WeatherGeocodingResult(name, region, country, latitude, longitude));
            }

            return parsed;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static bool TryReadString(JsonElement item, string propertyName, out string value)
    {
        value = string.Empty;
        if (!item.TryGetProperty(propertyName, out var element)
            || element.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        var trimmed = element.GetString()?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return false;
        }

        value = trimmed;
        return true;
    }

    private static bool TryReadCoordinate(JsonElement item, string propertyName, out double value)
    {
        value = 0;
        return item.TryGetProperty(propertyName, out var element)
            && element.ValueKind == JsonValueKind.Number
            && element.TryGetDouble(out value)
            && double.IsFinite(value);
    }
}
