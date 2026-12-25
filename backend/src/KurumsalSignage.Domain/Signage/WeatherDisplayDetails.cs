namespace KurumsalSignage.Domain.Signage;

/// <summary>Signage ekranında gösterilecek tek hava durumu detayı (spec 0015 R-4).</summary>
public sealed record WeatherDetailDisplay(string Key, string Label, string Value);

/// <summary>
/// Seçilebilir hava durumu detayları (spec 0015 R-2, R-4, R-5): kanonik anahtarlar, sabit sıra,
/// Türkçe etiketler, doğrulama/tekilleştirme ve okumadan gösterim satırlarına projeksiyon.
/// </summary>
public static class WeatherDisplayDetails
{
    public const string FeelsLike = "feels-like";
    public const string Humidity = "humidity";
    public const string WindSpeed = "wind-speed";
    public const string WindDirection = "wind-direction";
    public const string Precipitation = "precipitation";

    // B-25: sağlayıcıdan gelebilecek aşırı büyük sonlu değerler int cast'ini taşırmasın;
    // fiziksel olarak anlamsız değer yalnız kendi detayını atlar (spec 0015 R-5).
    private const double MaxPlausibleMagnitude = 10_000;

    private static readonly (string Key, string Label)[] OrderedKeys =
    [
        (FeelsLike, "Hissedilen"),
        (Humidity, "Nem"),
        (WindSpeed, "Rüzgâr"),
        (WindDirection, "Rüzgâr yönü"),
        (Precipitation, "Yağış")
    ];

    public static IReadOnlyList<string> AllKeys { get; } =
        OrderedKeys.Select(entry => entry.Key).ToList();

    /// <summary>
    /// İstenen detayları doğrular ve sabit sıraya göre tekilleştirir. null/boş → boş seçim;
    /// bilinmeyen (veya null) anahtar → false; yinelenen anahtarlar tekilleştirilir.
    /// </summary>
    public static bool TryNormalize(IEnumerable<string>? requested, out IReadOnlyList<string> normalized)
    {
        var selected = new HashSet<string>(StringComparer.Ordinal);
        if (requested is not null)
        {
            foreach (var key in requested)
            {
                if (key is null || !AllKeys.Contains(key, StringComparer.Ordinal))
                {
                    normalized = [];
                    return false;
                }

                selected.Add(key);
            }
        }

        normalized = OrderedKeys
            .Where(entry => selected.Contains(entry.Key))
            .Select(entry => entry.Key)
            .ToList();
        return true;
    }

    /// <summary>
    /// Seçilen ve okumada geçerli değeri olan detayları sabit sırayla etiketli satırlara çevirir.
    /// Eksik veya geçersiz bir detay yalnız kendisini atlar (spec 0015 R-5).
    /// </summary>
    public static IReadOnlyList<WeatherDetailDisplay> BuildDetails(
        WeatherReading reading,
        IReadOnlyList<string> selectedKeys)
    {
        var result = new List<WeatherDetailDisplay>();
        foreach (var (key, label) in OrderedKeys)
        {
            if (!selectedKeys.Contains(key, StringComparer.Ordinal))
            {
                continue;
            }

            var value = FormatValue(reading, key);
            if (value is not null)
            {
                result.Add(new WeatherDetailDisplay(key, label, value));
            }
        }

        return result;
    }

    public static string Serialize(IReadOnlyList<string> normalizedKeys) =>
        string.Join(",", normalizedKeys);

    /// <summary>Kayıtlı virgüllü listeyi okur; boşlukları kırpar, boş öğeleri atar.</summary>
    public static IReadOnlyList<string> Deserialize(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
        {
            return [];
        }

        return stored
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    private static string? FormatValue(WeatherReading reading, string key) => key switch
    {
        FeelsLike => WeatherFormatting.IsFinite(reading.ApparentTemperatureC) is { } feels
            && feels is >= -MaxPlausibleMagnitude and <= MaxPlausibleMagnitude
            ? $"{WeatherFormatting.RoundCelsius(feels)}°C"
            : null,
        Humidity => WeatherFormatting.IsFinite(reading.RelativeHumidityPercent) is { } humidity
            && humidity is >= 0 and <= 100
            ? $"%{WeatherFormatting.RoundToWhole(humidity)}"
            : null,
        WindSpeed => WeatherFormatting.IsFinite(reading.WindSpeedKmh) is { } windSpeed
            && windSpeed is >= 0 and <= MaxPlausibleMagnitude
            ? $"{WeatherFormatting.RoundToWhole(windSpeed)} km/sa"
            : null,
        WindDirection => WeatherFormatting.IsFinite(reading.WindDirectionDegrees) is { } windDirection
            ? WeatherFormatting.CompassDirection(windDirection)
            : null,
        Precipitation => WeatherFormatting.IsFinite(reading.PrecipitationMm) is { } precipitation
            && precipitation >= 0
            ? $"{WeatherFormatting.FormatPrecipitation(precipitation)} mm"
            : null,
        _ => null
    };
}
