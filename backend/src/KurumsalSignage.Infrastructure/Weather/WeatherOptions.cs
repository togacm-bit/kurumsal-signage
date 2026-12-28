using System.Globalization;
using KurumsalSignage.Application.Signage;
using Microsoft.Extensions.Configuration;

namespace KurumsalSignage.Infrastructure.Weather;

/// <summary>
/// Sunucu taraflı hava durumu yapılandırması (spec 0004 R-4; 0034 konum seçimi). Eksik/geçersiz
/// servis adresi veya periyot uygulamayı durdurmaz; hava durumu devre dışı kalır ve neden
/// <see cref="ValidationError"/> olur. Enlem/boylam ortam değişkenleri artık yalnız yedek
/// konumdur: ikisi de geçerliyse <see cref="Location"/> dolar; yoksa veya geçersizse yönetici
/// seçimi beklenir ve kayıtlı konum yine kullanılabilir.
/// </summary>
public sealed record WeatherOptions
{
    public const string SectionName = "Weather";
    public const int DefaultRefreshIntervalMinutes = 30;
    public const int MinRefreshIntervalMinutes = 1;
    public const int MaxRefreshIntervalMinutes = 120;

    public bool IsEnabled { get; init; }

    public string? ValidationError { get; init; }

    public Uri? BaseAddress { get; init; }

    /// <summary>Ortam değişkeniyle verilen yedek konum; yoksa veya geçersizse null.</summary>
    public WeatherCoordinates? Location { get; init; }

    public int RefreshIntervalMinutes { get; init; } = DefaultRefreshIntervalMinutes;

    public static WeatherOptions FromConfiguration(IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);
        var baseAddressRaw = section["BaseAddress"];
        var intervalRaw = section["RefreshIntervalMinutes"];

        if (string.IsNullOrWhiteSpace(baseAddressRaw))
        {
            return Disabled("Weather:BaseAddress eksik veya boş.");
        }

        if (!Uri.TryCreate(baseAddressRaw.Trim(), UriKind.Absolute, out var baseAddress)
            || baseAddress.Scheme != Uri.UriSchemeHttps)
        {
            return Disabled("Weather:BaseAddress mutlak bir https adresi olmalıdır.");
        }

        var interval = DefaultRefreshIntervalMinutes;
        if (intervalRaw is not null)
        {
            if (string.IsNullOrWhiteSpace(intervalRaw)
                || !int.TryParse(intervalRaw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out interval)
                || interval < MinRefreshIntervalMinutes
                || interval > MaxRefreshIntervalMinutes)
            {
                return Disabled("Weather:RefreshIntervalMinutes 1 ile 120 arasında bir tam sayı olmalıdır.");
            }
        }

        var latitudeRaw = section["Latitude"];
        var longitudeRaw = section["Longitude"];
        WeatherCoordinates? location = null;
        string? locationNote = null;
        if (string.IsNullOrWhiteSpace(latitudeRaw) && string.IsNullOrWhiteSpace(longitudeRaw))
        {
            locationNote = null;
        }
        else if (!TryParseFiniteDouble(latitudeRaw, out var latitude) || latitude < -90 || latitude > 90
            || !TryParseFiniteDouble(longitudeRaw, out var longitude) || longitude < -180 || longitude > 180)
        {
            locationNote = "Weather:Latitude/Weather:Longitude geçersiz veya eksik; ortam yedeği kullanılmıyor.";
        }
        else
        {
            location = new WeatherCoordinates(latitude, longitude);
        }

        return new WeatherOptions
        {
            IsEnabled = true,
            ValidationError = locationNote,
            BaseAddress = baseAddress,
            Location = location,
            RefreshIntervalMinutes = interval
        };
    }

    private static bool TryParseFiniteDouble(string? raw, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        return double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && double.IsFinite(value);
    }

    private static WeatherOptions Disabled(string error) =>
        new() { IsEnabled = false, ValidationError = error };
}
