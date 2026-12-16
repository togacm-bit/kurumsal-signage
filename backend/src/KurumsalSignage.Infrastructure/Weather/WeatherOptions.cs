using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace KurumsalSignage.Infrastructure.Weather;

/// <summary>
/// Sunucu taraflı hava durumu yapılandırması (spec 0004 R-4). Eksik/geçersiz yapılandırma
/// uygulamayı durdurmaz; hava durumu devre dışı kalır ve neden <see cref="ValidationError"/> olur.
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

    public double Latitude { get; init; }

    public double Longitude { get; init; }

    public int RefreshIntervalMinutes { get; init; } = DefaultRefreshIntervalMinutes;

    public static WeatherOptions FromConfiguration(IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);
        var baseAddressRaw = section["BaseAddress"];
        var latitudeRaw = section["Latitude"];
        var longitudeRaw = section["Longitude"];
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

        if (!TryParseFiniteDouble(latitudeRaw, out var latitude) || latitude < -90 || latitude > 90)
        {
            return Disabled("Weather:Latitude -90 ile 90 arasında olmalıdır.");
        }

        if (!TryParseFiniteDouble(longitudeRaw, out var longitude) || longitude < -180 || longitude > 180)
        {
            return Disabled("Weather:Longitude -180 ile 180 arasında olmalıdır.");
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

        return new WeatherOptions
        {
            IsEnabled = true,
            BaseAddress = baseAddress,
            Latitude = latitude,
            Longitude = longitude,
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
