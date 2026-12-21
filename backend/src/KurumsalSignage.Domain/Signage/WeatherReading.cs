namespace KurumsalSignage.Domain.Signage;

/// <summary>
/// Hava durumu okuması: kısa Türkçe açıklama ve tam sayı sıcaklık (°C) (spec 0004 R-1, R-6) ile
/// isteğe bağlı gösterim detayları (spec 0015 R-2, R-5). Eksik/geçersiz detay null kalır.
/// </summary>
public sealed record WeatherReading(
    string Description,
    int TemperatureC,
    double? ApparentTemperatureC = null,
    double? RelativeHumidityPercent = null,
    double? WindSpeedKmh = null,
    double? WindDirectionDegrees = null,
    double? PrecipitationMm = null);
