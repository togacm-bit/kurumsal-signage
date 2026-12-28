using System.Net;
using System.Text;
using System.Text.Json;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Signage;
using KurumsalSignage.Infrastructure.Weather;
using KurumsalSignage.IntegrationTests.Fixtures;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class WeatherLocationSettingsTests : IdentityTestBase
{
    private const string WeatherSettingsUrl = "/api/signage/weather/settings";
    private const string ScreenUrl = "/api/signage/screen";
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);

    public WeatherLocationSettingsTests(PostgresFixture postgres) : base(postgres)
    {
    }

    private static Dictionary<string, string?> ValidWeatherSettings() => new()
    {
        ["Weather:BaseAddress"] = "https://weather.test/v1/forecast",
        ["Weather:Latitude"] = "41.0083",
        ["Weather:Longitude"] = "28.9784",
        ["Weather:GeocodingBaseAddress"] = "https://geocoding.test/v1/search",
        ["Weather:RefreshIntervalMinutes"] = "30"
    };

    private async Task<HttpClient> CreateAdminAtNowAsync(TestWeatherProvider? provider = null)
    {
        Clock.Set(Now);
        Factory.WeatherSettings = ValidWeatherSettings();
        Factory.WeatherProvider = provider ?? new TestWeatherProvider();
        return await CreateAdminClientAsync();
    }

    private static async Task<HttpResponseMessage> RawPutAsync(HttpClient client, string rawBody)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, WeatherSettingsUrl)
        {
            Content = new StringContent(rawBody, Encoding.UTF8, "application/json")
        };
        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(client);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return await client.SendAsync(request);
    }

    private static async Task<JsonDocument> GetSettingsAsync(HttpClient client)
    {
        using var response = await client.GetAsync(WeatherSettingsUrl);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    private static object Location(string name = "İstanbul", double latitude = 41.0083, double longitude = 28.9784) =>
        new { name, latitude, longitude };

    [Fact]
    public async Task PutWeatherSettings_SavesAndClearsLocation_WithDetailsIndependent()
    {
        var admin = await CreateAdminAtNowAsync();

        using (var initial = await GetSettingsAsync(admin))
        {
            Assert.Equal(JsonValueKind.Null, initial.RootElement.GetProperty("location").ValueKind);
        }

        using (var saved = await PutAsync(admin, WeatherSettingsUrl, new
               {
                   details = new[] { "humidity" },
                   location = Location()
               }))
        {
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            using var json = await ReadJsonAsync(saved);
            Assert.Equal(["humidity"], json.RootElement.GetProperty("details").EnumerateArray().Select(item => item.GetString()!).ToArray());
            var location = json.RootElement.GetProperty("location");
            Assert.Equal("İstanbul", location.GetProperty("name").GetString());
            Assert.Equal(41.0083, location.GetProperty("latitude").GetDouble(), 4);
            Assert.Equal(28.9784, location.GetProperty("longitude").GetDouble(), 4);
        }

        using (var readBack = await GetSettingsAsync(admin))
        {
            Assert.Equal("İstanbul", readBack.RootElement.GetProperty("location").GetProperty("name").GetString());
            Assert.Equal(["humidity"], readBack.RootElement.GetProperty("details").EnumerateArray().Select(item => item.GetString()!).ToArray());
        }

        // Detayları değiştirmek kayıtlı konumu bozmaz (location alanı yok).
        using (var detailsOnly = await PutAsync(admin, WeatherSettingsUrl, new { details = new[] { "wind-speed" } }))
        {
            Assert.Equal(HttpStatusCode.OK, detailsOnly.StatusCode);
            using var json = await ReadJsonAsync(detailsOnly);
            Assert.Equal("İstanbul", json.RootElement.GetProperty("location").GetProperty("name").GetString());
            Assert.Equal(["wind-speed"], json.RootElement.GetProperty("details").EnumerateArray().Select(item => item.GetString()!).ToArray());
        }

        // null konum kayıtlı konumu siler, detaylar korunur.
        using (var cleared = await PutAsync(admin, WeatherSettingsUrl, new
               {
                   details = new[] { "wind-speed" },
                   location = (object?)null
               }))
        {
            Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
            using var json = await ReadJsonAsync(cleared);
            Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("location").ValueKind);
            Assert.Equal(["wind-speed"], json.RootElement.GetProperty("details").EnumerateArray().Select(item => item.GetString()!).ToArray());
        }

        using (var afterClear = await GetSettingsAsync(admin))
        {
            Assert.Equal(JsonValueKind.Null, afterClear.RootElement.GetProperty("location").ValueKind);
        }
    }

    [Fact]
    public async Task PutWeatherSettings_RejectsInvalidLocationAndSavesNothing()
    {
        var admin = await CreateAdminAtNowAsync();
        using (var seed = await PutAsync(admin, WeatherSettingsUrl, new
               {
                   details = new[] { "humidity" },
                   location = Location()
               }))
        {
            Assert.Equal(HttpStatusCode.OK, seed.StatusCode);
        }

        var longName = new string('a', 201);
        var invalidBodies = new[]
        {
            """{"details":["wind-speed"],"location":{"name":"","latitude":41,"longitude":29}}""",
            "{\"details\":[\"wind-speed\"],\"location\":{\"name\":\"" + longName + "\",\"latitude\":41,\"longitude\":29}}",
            """{"details":["wind-speed"],"location":{"name":"İstanbul","latitude":90.1,"longitude":29}}""",
            """{"details":["wind-speed"],"location":{"name":"İstanbul","latitude":41,"longitude":-180.1}}""",
            """{"details":["wind-speed"],"location":{"name":"İstanbul","latitude":"41","longitude":29}}""",
            """{"details":["wind-speed"],"location":{"name":"İstanbul","latitude":41}}""",
            """{"details":["wind-speed"],"location":"İstanbul"}""",
            """{"details":["wind-speed"],"location":[]}"""
        };

        foreach (var body in invalidBodies)
        {
            using var response = await RawPutAsync(admin, body);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.False(string.IsNullOrWhiteSpace(problem.RootElement.GetProperty("title").GetString()));
        }

        using var unchanged = await GetSettingsAsync(admin);
        Assert.Equal(["humidity"], unchanged.RootElement.GetProperty("details").EnumerateArray().Select(item => item.GetString()!).ToArray());
        Assert.Equal("İstanbul", unchanged.RootElement.GetProperty("location").GetProperty("name").GetString());
    }
}
