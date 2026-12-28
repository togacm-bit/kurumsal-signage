using System.Net;
using System.Text.Json;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Infrastructure.Weather;

namespace KurumsalSignage.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class OpenMeteoWeatherProviderTests
{
    private static readonly WeatherCoordinates Coordinates = new(41.0083, 28.9784);

    private static WeatherOptions Options() => new()
    {
        IsEnabled = true,
        BaseAddress = new Uri("https://weather.test/v1/forecast")
    };

    private static OpenMeteoWeatherProvider Provider(string responseJson, out Func<string?> capturedUrl)
    {
        string? url = null;
        var factory = new FakeHttpClientFactory(request =>
        {
            url = request.RequestUri?.AbsoluteUri;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseJson, System.Text.Encoding.UTF8, "application/json")
            };
        });
        capturedUrl = () => url;
        return new OpenMeteoWeatherProvider(factory, Options());
    }

    [Fact]
    public async Task FetchCurrentAsync_RequestsAllCurrentFieldsAndMapsOptionalDetails()
    {
        const string json = """
            {
              "current": {
                "temperature_2m": 12.6,
                "weather_code": 2,
                "relative_humidity_2m": 47.6,
                "apparent_temperature": 14.6,
                "precipitation": 0.5,
                "wind_speed_10m": 12.4,
                "wind_direction_10m": 300
              }
            }
            """;
        var provider = Provider(json, out var capturedUrl);

        var reading = await provider.FetchCurrentAsync(Coordinates, CancellationToken.None);

        Assert.NotNull(reading);
        Assert.Equal("Parçalı bulutlu", reading!.Description);
        Assert.Equal(13, reading.TemperatureC);
        Assert.Equal(14.6, reading.ApparentTemperatureC);
        Assert.Equal(47.6, reading.RelativeHumidityPercent);
        Assert.Equal(12.4, reading.WindSpeedKmh);
        Assert.Equal(300, reading.WindDirectionDegrees);
        Assert.Equal(0.5, reading.PrecipitationMm);

        var url = capturedUrl();
        Assert.NotNull(url);
        foreach (var field in new[]
                 {
                     "temperature_2m", "weather_code", "relative_humidity_2m", "apparent_temperature",
                     "precipitation", "wind_speed_10m", "wind_direction_10m"
                 })
        {
            Assert.Contains(field, url);
        }
    }

    [Fact]
    public async Task FetchCurrentAsync_MapsOptionalDetailsAndIgnoresInvalidOptionalFields()
    {
        const string json = """
            {
              "current": {
                "temperature_2m": 20,
                "weather_code": 0,
                "relative_humidity_2m": "nem-yok",
                "apparent_temperature": null,
                "precipitation": 1.5,
                "wind_direction_10m": -30
              }
            }
            """;
        var provider = Provider(json, out _);

        var reading = await provider.FetchCurrentAsync(Coordinates, CancellationToken.None);

        Assert.NotNull(reading);
        Assert.Equal("Açık", reading!.Description);
        Assert.Equal(20, reading.TemperatureC);
        Assert.Null(reading.RelativeHumidityPercent);
        Assert.Null(reading.ApparentTemperatureC);
        Assert.Null(reading.WindSpeedKmh);
        Assert.Equal(1.5, reading.PrecipitationMm);
        // Sağlayıcı sonlu sayıyı olduğu gibi taşır; negatif derece gösterim katmanında normalize edilir.
        Assert.Equal(-30, reading.WindDirectionDegrees);
    }

    [Fact]
    public async Task FetchCurrentAsync_ReturnsNullWhenCoreFieldsMissing()
    {
        var withoutTemperature = Provider("""{ "current": { "weather_code": 0 } }""", out _);
        var withoutCode = Provider("""{ "current": { "temperature_2m": 20, "precipitation": 0.5 } }""", out _);

        Assert.Null(await withoutTemperature.FetchCurrentAsync(Coordinates, CancellationToken.None));
        Assert.Null(await withoutCode.FetchCurrentAsync(Coordinates, CancellationToken.None));
    }

    private sealed class FakeHttpClientFactory(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new StubHandler(responder));
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
