using KurumsalSignage.Infrastructure.Weather;
using Microsoft.Extensions.Configuration;

namespace KurumsalSignage.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class WeatherGeocodingOptionsTests
{
    private static Dictionary<string, string?> Case(params (string Key, string? Value)[] entries) =>
        entries.ToDictionary(entry => entry.Key, entry => entry.Value);

    private static WeatherGeocodingOptions Parse(Dictionary<string, string?> entries)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(entries)
            .Build();
        return WeatherGeocodingOptions.FromConfiguration(configuration);
    }

    public static TheoryData<Dictionary<string, string?>> InvalidCases => new()
    {
        // Eksik, boş, whitespace, http veya göreli adres
        Case(),
        Case(("Weather:GeocodingBaseAddress", "")),
        Case(("Weather:GeocodingBaseAddress", "   ")),
        Case(("Weather:GeocodingBaseAddress", "http://geocoding.test/v1/search")),
        Case(("Weather:GeocodingBaseAddress", "/v1/search"))
    };

    [Theory]
    [MemberData(nameof(InvalidCases))]
    public void InvalidConfiguration_DisablesGeocodingWithReason(Dictionary<string, string?> entries)
    {
        var options = Parse(entries);

        Assert.False(options.IsEnabled);
        Assert.False(string.IsNullOrWhiteSpace(options.ValidationError));
        Assert.Null(options.BaseAddress);
    }

    [Fact]
    public void ValidHttpsConfiguration_EnablesGeocoding()
    {
        var options = Parse(Case(
            ("Weather:GeocodingBaseAddress", "https://geocoding.test/v1/search")));

        Assert.True(options.IsEnabled);
        Assert.Null(options.ValidationError);
        Assert.Equal("https://geocoding.test/v1/search", options.BaseAddress!.AbsoluteUri);
    }
}
