using System.Globalization;

namespace KurumsalSignage.Domain.Signage;

/// <summary>
/// Hava durumu gösterim ve tazelik kuralları (spec 0004 R-5, R-6; spec 0015 R-4): WMO koşul
/// kodu → kısa Türkçe açıklama, sıcaklık yuvarlama (en yakın tam sayı, yarımda +∞ yönü),
/// 8 yönlü Türk pusulası ve 2 saatlik tazelik sınırı.
/// </summary>
public static class WeatherFormatting
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(2);

    private static readonly string[] CompassPoints = ["K", "KD", "D", "GD", "G", "GB", "B", "KB"];

    /// <summary>Veri yaşı 2 saatten küçükse tazedir; tam 2 saat bayat sayılır (spec 0004 R-5).</summary>
    public static bool IsFresh(DateTimeOffset fetchedAtUtc, DateTimeOffset nowUtc) =>
        nowUtc - fetchedAtUtc < MaxAge;

    /// <summary>Sonlu bir sayıysa değeri, değilse (null/NaN/sonsuz) null döner.</summary>
    public static double? IsFinite(double? value) =>
        value is { } finite && double.IsFinite(finite) ? finite : null;

    /// <summary>En yakın tam sayı; yarım değerler yukarı (+∞ yönü) yuvarlanır (12.5→13, -1.5→-1).</summary>
    public static int RoundCelsius(double temperatureC) => RoundToWhole(temperatureC);

    /// <summary>En yakın tam sayıya yuvarlama (yarımda +∞ yönü; nem ve rüzgâr hızı için spec 0015 R-4).</summary>
    public static int RoundToWhole(double value) =>
        checked((int)Math.Floor(value + 0.5));

    /// <summary>Yağışı tek ondalık basamakla Türkçe virgülle biçimler (ör. 0,5 mm); kültürden bağımsız.</summary>
    public static string FormatPrecipitation(double millimeters)
    {
        var rounded = Math.Round(millimeters, 1, MidpointRounding.AwayFromZero);
        return rounded.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',');
    }

    /// <summary>
    /// Dereceyi 8 yönlü Türk pusulası kısaltmasına çevirir (spec 0015 R-4): önce [0, 360) aralığına
    /// normalize edilir, en yakın 45°'lik sektöre yuvarlanır (22,5° sınırı bir üst yöne gider),
    /// sonlu olmayan girdi için null döner.
    /// </summary>
    public static string? CompassDirection(double degrees)
    {
        if (!double.IsFinite(degrees))
        {
            return null;
        }

        var normalized = ((degrees % 360) + 360) % 360;
        var index = ((int)Math.Floor((normalized + 22.5) / 45)) % CompassPoints.Length;
        return CompassPoints[index];
    }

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
