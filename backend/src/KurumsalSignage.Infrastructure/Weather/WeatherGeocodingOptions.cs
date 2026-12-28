using Microsoft.Extensions.Configuration;

namespace KurumsalSignage.Infrastructure.Weather;

/// <summary>
/// Dış konum arama servisi yapılandırması (spec 0034). Eksik/geçersiz adres uygulamayı
/// durdurmaz; yalnız konum araması devre dışı kalır ve neden <see cref="ValidationError"/> olur.
/// </summary>
public sealed record WeatherGeocodingOptions
{
    public const string SectionName = "Weather";
    public const string BaseAddressKey = "GeocodingBaseAddress";

    public bool IsEnabled { get; init; }

    public string? ValidationError { get; init; }

    public Uri? BaseAddress { get; init; }

    public static WeatherGeocodingOptions FromConfiguration(IConfiguration configuration)
    {
        var raw = configuration.GetSection(SectionName)[BaseAddressKey];
        if (string.IsNullOrWhiteSpace(raw))
        {
            return Disabled("Weather:GeocodingBaseAddress eksik veya boş.");
        }

        if (!Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var baseAddress)
            || baseAddress.Scheme != Uri.UriSchemeHttps)
        {
            return Disabled("Weather:GeocodingBaseAddress mutlak bir https adresi olmalıdır.");
        }

        return new WeatherGeocodingOptions { IsEnabled = true, BaseAddress = baseAddress };
    }

    private static WeatherGeocodingOptions Disabled(string error) =>
        new() { IsEnabled = false, ValidationError = error };
}
