namespace KurumsalSignage.Domain.Signage;

/// <summary>
/// Hava durumu gösterim ve tazelik kuralları (spec 0004 R-5, R-6): WMO koşul kodu → kısa Türkçe
/// açıklama, sıcaklık yuvarlama (en yakın tam sayı, yarımda +∞ yönü) ve 2 saatlik tazelik sınırı.
/// </summary>
public static class WeatherFormatting
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(2);

    /// <summary>Veri yaşı 2 saatten küçükse tazedir; tam 2 saat bayat sayılır (spec 0004 R-5).</summary>
    public static bool IsFresh(DateTimeOffset fetchedAtUtc, DateTimeOffset nowUtc) =>
        nowUtc - fetchedAtUtc < MaxAge;

    /// <summary>En yakın tam sayı; yarım değerler yukarı (+∞ yönü) yuvarlanır (12.5→13, -1.5→-1).</summary>
    public static int RoundCelsius(double temperatureC) =>
        checked((int)Math.Floor(temperatureC + 0.5));

    /// <summary>WMO hava koşulu kodunu kısa Türkçe açıklamaya eşler; bilinmeyen kod genel açıklamadır.</summary>
    public static string Describe(int weatherCode) => weatherCode switch
    {
        0 => "Açık",
        1 or 2 => "Parçalı bulutlu",
        3 => "Kapalı",
        45 or 48 => "Sisli",
        51 or 53 or 55 or 56 or 57 => "Çisenti",
        61 or 63 or 65 or 66 or 67 or 80 or 81 or 82 => "Yağmurlu",
        71 or 73 or 75 or 77 or 85 or 86 => "Karlı",
        95 or 96 or 99 => "Fırtınalı",
        _ => "Hava durumu"
    };
}
