using System.Globalization;
using KurumsalSignage.Infrastructure.Weather;
using Microsoft.Extensions.Configuration;

namespace KurumsalSignage.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class WeatherOptionsTests
{
    private static Dictionary<string, string?> Case(params (string Key, string? Value)[] entries) =>
        entries.ToDictionary(entry => entry.Key, entry => entry.Value);

    private static WeatherOptions Parse(Dictionary<string, string?> entries, CultureInfo? culture = null)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            if (culture is not null)
            {
                CultureInfo.CurrentCulture = culture;
            }

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(entries)
                .Build();
            return WeatherOptions.FromConfiguration(configuration);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    public static TheoryData<Dictionary<string, string?>> InvalidCases => new()
    {
        // BaseAddress eksik, boş, whitespace, http veya göreli
        Case(("Weather:Latitude", "41"), ("Weather:Longitude", "29")),
        Case(("Weather:BaseAddress", ""), ("Weather:Latitude", "41"), ("Weather:Longitude", "29")),
        Case(("Weather:BaseAddress", "   "), ("Weather:Latitude", "41"), ("Weather:Longitude", "29")),
        Case(("Weather:BaseAddress", "http://weather.test/v1"), ("Weather:Latitude", "41"), ("Weather:Longitude", "29")),
        Case(("Weather:BaseAddress", "/v1/forecast"), ("Weather:Latitude", "41"), ("Weather:Longitude", "29")),
        // Latitude eksik, boş, whitespace, sınır dışı, sayısal değil
        Case(("Weather:BaseAddress", "https://weather.test/v1"), ("Weather:Longitude", "29")),
        Case(("Weather:BaseAddress", "https://weather.test/v1"), ("Weather:Latitude", ""), ("Weather:Longitude", "29")),
        Case(("Weather:BaseAddress", "https://weather.test/v1"), ("Weather:Latitude", "   "), ("Weather:Longitude", "29")),
        Case(("Weather:BaseAddress", "https://weather.test/v1"), ("Weather:Latitude", "90.1"), ("Weather:Longitude", "29")),
        Case(("Weather:BaseAddress", "https://weather.test/v1"), ("Weather:Latitude", "-90.1"), ("Weather:Longitude", "29")),
        Case(("Weather:BaseAddress", "https://weather.test/v1"), ("Weather:Latitude", "abc"), ("Weather:Longitude", "29")),
        Case(("Weather:BaseAddress", "https://weather.test/v1"), ("Weather:Latitude", "NaN"), ("Weather:Longitude", "29")),
        Case(("Weather:BaseAddress", "https://weather.test/v1"), ("Weather:Latitude", "Infinity"), ("Weather:Longitude", "29")),
        // Longitude eksik, boş, sınır dışı
        Case(("Weather:BaseAddress", "https://weather.test/v1"), ("Weather:Latitude", "41")),
        Case(("Weather:BaseAddress", "https://weather.test/v1"), ("Weather:Latitude", "41"), ("Weather:Longitude", "")),
        Case(("Weather:BaseAddress", "https://weather.test/v1"), ("Weather:Latitude", "41"), ("Weather:Longitude", "180.1")),
        Case(("Weather:BaseAddress", "https://weather.test/v1"), ("Weather:Latitude", "41"), ("Weather:Longitude", "-180.1")),
        // RefreshIntervalMinutes boş, geçersiz, sınır dışı
        Case(("Weather:BaseAddress", "https://weather.test/v1"), ("Weather:Latitude", "41"), ("Weather:Longitude", "29"), ("Weather:RefreshIntervalMinutes", "")),
        Case(("Weather:BaseAddress", "https://weather.test/v1"), ("Weather:Latitude", "41"), ("Weather:Longitude", "29"), ("Weather:RefreshIntervalMinutes", "0")),
        Case(("Weather:BaseAddress", "https://weather.test/v1"), ("Weather:Latitude", "41"), ("Weather:Longitude", "29"), ("Weather:RefreshIntervalMinutes", "121")),
        Case(("Weather:BaseAddress", "https://weather.test/v1"), ("Weather:Latitude", "41"), ("Weather:Longitude", "29"), ("Weather:RefreshIntervalMinutes", "-1")),
        Case(("Weather:BaseAddress", "https://weather.test/v1"), ("Weather:Latitude", "41"), ("Weather:Longitude", "29"), ("Weather:RefreshIntervalMinutes", "abc"))
    };

    [Theory]
    [MemberData(nameof(InvalidCases))]
    public void InvalidConfiguration_DisablesWeatherWithReason(Dictionary<string, string?> entries)
    {
        var options = Parse(entries);

        Assert.False(options.IsEnabled);
        Assert.False(string.IsNullOrWhiteSpace(options.ValidationError));
    }

    [Fact]
    public void ValidConfiguration_EnablesWeatherAndDefaultsIntervalTo30()
    {
        var options = Parse(Case(
            ("Weather:BaseAddress", "https://weather.test/v1/forecast"),
            ("Weather:Latitude", "41.0083"),
            ("Weather:Longitude", "28.9784")));

        Assert.True(options.IsEnabled);
        Assert.Equal("https://weather.test/v1/forecast", options.BaseAddress!.AbsoluteUri);
        Assert.Equal(41.0083, options.Latitude);
        Assert.Equal(28.9784, options.Longitude);
        Assert.Equal(30, options.RefreshIntervalMinutes);
    }

    [Theory]
    [InlineData(-90, -180, 1)]
    [InlineData(90, 180, 120)]
    [InlineData(0, 0, 30)]
    public void BoundaryValues_AreAccepted(double latitude, double longitude, int interval)
    {
        var options = Parse(Case(
            ("Weather:BaseAddress", "https://weather.test/v1"),
            ("Weather:Latitude", latitude.ToString(CultureInfo.InvariantCulture)),
            ("Weather:Longitude", longitude.ToString(CultureInfo.InvariantCulture)),
            ("Weather:RefreshIntervalMinutes", interval.ToString(CultureInfo.InvariantCulture))));

        Assert.True(options.IsEnabled);
        Assert.Equal(latitude, options.Latitude);
        Assert.Equal(longitude, options.Longitude);
        Assert.Equal(interval, options.RefreshIntervalMinutes);
    }

    [Fact]
    public void CultureDependentValues_AreParsedWithInvariantCulture()
    {
        var turkish = new CultureInfo("tr-TR");
        Assert.Equal(",", turkish.NumberFormat.NumberDecimalSeparator);

        var options = Parse(Case(
            ("Weather:BaseAddress", "https://weather.test/v1"),
            ("Weather:Latitude", "41.0083"),
            ("Weather:Longitude", "28.9784"),
            ("Weather:RefreshIntervalMinutes", "45")), turkish);

        Assert.True(options.IsEnabled);
        Assert.Equal(41.0083, options.Latitude);
        Assert.Equal(28.9784, options.Longitude);
        Assert.Equal(45, options.RefreshIntervalMinutes);
    }
}
