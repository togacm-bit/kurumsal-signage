namespace KurumsalSignage.Domain.Signage;

/// <summary>Hava durumu okuması: kısa Türkçe açıklama ve tam sayı sıcaklık (°C) (spec 0004 R-1, R-6).</summary>
public sealed record WeatherReading(string Description, int TemperatureC);
