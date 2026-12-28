namespace KurumsalSignage.Domain.Signage;

/// <summary>
/// Signage ekranının tekil ayar kaydı (Id = sabit): sayaç başlangıç günü ve orta alan bilgi metni
/// (spec 0003 R-4, R-7). Boş bilgi metni geçerli bir durumdur.
/// </summary>
public sealed class SignageSettings
{
    public const int InfoTextMaxLength = 4000;
    public const int WeatherDetailsMaxLength = 128;
    public const int WeatherLocationMaxLength = 200;
    public static readonly Guid SingletonId = Guid.Parse("00000000-0000-0000-0000-000000000001");

    private SignageSettings()
    {
    }

    private SignageSettings(Guid id, DateOnly? counterStartDate, string infoText)
    {
        Id = id;
        CounterStartDate = counterStartDate;
        InfoText = infoText;
        WeatherDetails = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>Kaza kaydı yokken sayacın saymaya başladığı gün; null = sayaç yapılandırılmadı.</summary>
    public DateOnly? CounterStartDate { get; private set; }

    public string InfoText { get; private set; } = string.Empty;

    /// <summary>Seçili hava durumu detaylarının virgülle ayrılmış kanonik anahtarları (spec 0015 R-2, R-3).</summary>
    public string WeatherDetails { get; private set; } = string.Empty;

    /// <summary>Yönetim ekranından seçilen konumun görünen adı (spec 0034); null = seçilmedi.</summary>
    public string? WeatherLocationName { get; private set; }

    /// <summary>Yönetim ekranından seçilen konumun enlemi (spec 0034).</summary>
    public double? WeatherLatitude { get; private set; }

    /// <summary>Yönetim ekranından seçilen konumun boylamı (spec 0034).</summary>
    public double? WeatherLongitude { get; private set; }

    /// <summary>Seçilen hava durumu konumunu doğrulanmış ad/enlem/boylam ile kaydeder (spec 0034).</summary>
    public void UpdateWeatherLocation(string name, double latitude, double longitude)
    {
        if (name is null)
        {
            throw new ArgumentNullException(nameof(name));
        }

        var trimmed = name.Trim();
        if (trimmed.Length == 0 || trimmed.Length > WeatherLocationMaxLength)
        {
            throw new ArgumentException(
                $"Konum adı 1 ile {WeatherLocationMaxLength} karakter arasında olmalıdır.",
                nameof(name));
        }

        if (!double.IsFinite(latitude) || latitude < -90 || latitude > 90)
        {
            throw new ArgumentOutOfRangeException(nameof(latitude));
        }

        if (!double.IsFinite(longitude) || longitude < -180 || longitude > 180)
        {
            throw new ArgumentOutOfRangeException(nameof(longitude));
        }

        WeatherLocationName = trimmed;
        WeatherLatitude = latitude;
        WeatherLongitude = longitude;
    }

    /// <summary>Yönetim ekranından seçilen konumu temizler; ortam yedeği varsa o kullanılır (spec 0034).</summary>
    public void ClearWeatherLocation()
    {
        WeatherLocationName = null;
        WeatherLatitude = null;
        WeatherLongitude = null;
    }

    /// <summary>Seçili hava durumu detaylarını (doğrulanmış, sabit sıralı) kaydeder.</summary>
    public void UpdateWeatherDetails(IReadOnlyList<string> normalizedDetails)
    {
        var serialized = WeatherDisplayDetails.Serialize(normalizedDetails);
        if (serialized.Length > WeatherDetailsMaxLength)
        {
            throw new ArgumentException(
                $"Hava durumu detayları en fazla {WeatherDetailsMaxLength} karakter olabilir.",
                nameof(normalizedDetails));
        }

        WeatherDetails = serialized;
    }

    public static SignageSettings Create(DateOnly? counterStartDate, string infoText)
    {
        if (infoText is null)
        {
            throw new ArgumentNullException(nameof(infoText));
        }

        if (infoText.Length > InfoTextMaxLength)
        {
            throw new ArgumentException($"Bilgi metni en fazla {InfoTextMaxLength} karakter olabilir.", nameof(infoText));
        }

        return new SignageSettings(SingletonId, counterStartDate, infoText);
    }

    public void Update(DateOnly? counterStartDate, string infoText)
    {
        if (infoText is null)
        {
            throw new ArgumentNullException(nameof(infoText));
        }

        if (infoText.Length > InfoTextMaxLength)
        {
            throw new ArgumentException($"Bilgi metni en fazla {InfoTextMaxLength} karakter olabilir.", nameof(infoText));
        }

        CounterStartDate = counterStartDate;
        InfoText = infoText;
    }
}
