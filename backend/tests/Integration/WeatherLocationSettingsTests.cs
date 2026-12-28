using System.Net;
using System.Text;
using System.Text.Json;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Application.Signage.Abstractions;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Signage;
using KurumsalSignage.Infrastructure.Weather;
using KurumsalSignage.IntegrationTests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class WeatherLocationSettingsTests : IdentityTestBase
{
    private const string WeatherSettingsUrl = "/api/signage/weather/settings";
    private const string ScreenUrl = "/api/signage/screen";
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);

    private readonly RecordingScreenNotifier _screenNotifier = new();

    public WeatherLocationSettingsTests(PostgresFixture postgres) : base(postgres)
    {
    }

    protected override SignageApiFactory CreateFactory() =>
        new(ConnectionString)
        {
            TestServices = services =>
            {
                services.RemoveAll<ISignageScreenNotifier>();
                services.AddSingleton<ISignageScreenNotifier>(sp =>
                {
                    _screenNotifier.Attach(sp.GetRequiredService<WeatherCache>());
                    return _screenNotifier;
                });
            }
        };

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
    [Fact]
    public async Task LocationChange_ClearsCache_RefreshesImmediately_AndPublishesScreenChanged()
    {
        var provider = new TestWeatherProvider();
        provider.SetDefault(_ => Task.FromResult<WeatherReading?>(new WeatherReading("Açık", 20)));
        var admin = await CreateAdminAtNowAsync(provider);
        var cache = Factory.Services.GetRequiredService<WeatherCache>();

        await WaitUntilAsync(() => cache.GetCurrent()?.Description == "Açık");
        _screenNotifier.PublishedWeather.Clear();

        // Kayıtlı konum kaydı: önce ClearCache + ScreenChanged (önbellek boş), sonra arka planda yeni konum çekimi.
        using (var saved = await PutAsync(admin, WeatherSettingsUrl, new
               {
                   details = new[] { "humidity" },
                   location = Location("Ankara", 39.9334, 32.8597)
               }))
        {
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        }

        await WaitUntilAsync(() => provider.Requests.Any(request =>
            Math.Abs(request.Latitude - 39.9334) < 0.0001 && Math.Abs(request.Longitude - 32.8597) < 0.0001));
        await WaitUntilAsync(() => _screenNotifier.PublishedWeather.Count >= 2);
        Assert.Equal(new string?[] { null, "Açık" }, _screenNotifier.PublishedWeather.Take(2).ToArray());

        // Konumu temizle → ortam yedeği (41.0083, 28.9784) hemen çekilir; yayın yine önce boş önbellekle gelir.
        _screenNotifier.PublishedWeather.Clear();
        using (var cleared = await PutAsync(admin, WeatherSettingsUrl, new
               {
                   details = new[] { "humidity" },
                   location = (object?)null
               }))
        {
            Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        }

        await WaitUntilAsync(() => provider.Requests.Any(request =>
            Math.Abs(request.Latitude - 41.0083) < 0.0001 && Math.Abs(request.Longitude - 28.9784) < 0.0001
            && provider.Requests.ToList().FindLastIndex(item =>
                Math.Abs(item.Latitude - 41.0083) < 0.0001) > 0));
        await WaitUntilAsync(() => _screenNotifier.PublishedWeather.Count >= 2);
        Assert.Equal(new string?[] { null, "Açık" }, _screenNotifier.PublishedWeather.Take(2).ToArray());
        Assert.Equal("Açık", cache.GetCurrent()!.Description);
    }

    [Fact]
    public async Task LocationPriority_UsesStoredLocationOverEnvironment_AndEnvFallbackWhenStoredMissing()
    {
        var provider = new TestWeatherProvider();
        provider.SetDefault(_ => Task.FromResult<WeatherReading?>(new WeatherReading("Açık", 20)));
        var admin = await CreateAdminAtNowAsync(provider);

        await WaitUntilAsync(() => provider.Requests.Any(request =>
            Math.Abs(request.Latitude - 41.0083) < 0.0001 && Math.Abs(request.Longitude - 28.9784) < 0.0001));

        using (var saved = await PutAsync(admin, WeatherSettingsUrl, new
               {
                   details = new[] { "humidity" },
                   location = Location("Ankara", 39.9334, 32.8597)
               }))
        {
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        }

        await WaitUntilAsync(() => provider.Requests[^1].Latitude == 39.9334);
        Assert.Equal(39.9334, provider.Requests[^1].Latitude);
        Assert.Equal(32.8597, provider.Requests[^1].Longitude);

        using (var cleared = await PutAsync(admin, WeatherSettingsUrl, new
               {
                   details = new[] { "humidity" },
                   location = (object?)null
               }))
        {
            Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        }

        await WaitUntilAsync(() => provider.Requests[^1].Latitude == 41.0083);
        Assert.Equal(41.0083, provider.Requests[^1].Latitude);
        Assert.Equal(28.9784, provider.Requests[^1].Longitude);
    }

    [Fact]
    public async Task Screen_UsesStoredLocationWeather_AndStaysHiddenWithoutLocationOrData()
    {
        var provider = new TestWeatherProvider();
        provider.SetDefault(_ => Task.FromResult<WeatherReading?>(new WeatherReading("Açık", 20)));
        Clock.Set(Now);
        Factory.WeatherSettings = new Dictionary<string, string?>
        {
            ["Weather:BaseAddress"] = "https://weather.test/v1/forecast",
            ["Weather:GeocodingBaseAddress"] = "https://geocoding.test/v1/search",
            ["Weather:RefreshIntervalMinutes"] = "30"
        };
        Factory.WeatherProvider = provider;
        var admin = await CreateAdminClientAsync();
        var (viewer, _) = await CreateActiveUserAsync(admin, "viewer-location-screen", UserRole.Viewer);

        using (var initial = await viewer.GetAsync(ScreenUrl))
        {
            Assert.Equal(HttpStatusCode.OK, initial.StatusCode);
            using var json = await ReadJsonAsync(initial);
            Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("weather").ValueKind);
        }
        Assert.Equal(0, provider.CallCount);

        using (var saved = await PutAsync(admin, WeatherSettingsUrl, new
               {
                   details = Array.Empty<string>(),
                   location = Location("Ankara", 39.9334, 32.8597)
               }))
        {
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        }

        await WaitUntilAsync(() => provider.CallCount >= 1);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        JsonElement weather = default;
        while (DateTime.UtcNow < deadline)
        {
            using var response = await viewer.GetAsync(ScreenUrl);
            using var json = await ReadJsonAsync(response);
            weather = json.RootElement.GetProperty("weather").Clone();
            if (weather.ValueKind == JsonValueKind.Object)
            {
                break;
            }

            await Task.Delay(25);
        }
        Assert.Equal(JsonValueKind.Object, weather.ValueKind);
        Assert.Equal("Açık", weather.GetProperty("description").GetString());

        using (var cleared = await PutAsync(admin, WeatherSettingsUrl, new
               {
                   details = Array.Empty<string>(),
                   location = (object?)null
               }))
        {
            Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        }

        using (var afterClear = await viewer.GetAsync(ScreenUrl))
        {
            using var json = await ReadJsonAsync(afterClear);
            Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("weather").ValueKind);
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(25);
        }

        Assert.True(condition(), "Beklenen koşul zaman aşımına uğradı.");
    }

    private sealed class RecordingScreenNotifier : ISignageScreenNotifier
    {
        private WeatherCache? _cache;

        public List<string?> PublishedWeather { get; } = new();

        public void Attach(WeatherCache cache) => _cache = cache;

        public Task PublishChangedAsync(CancellationToken cancellationToken)
        {
            PublishedWeather.Add(_cache?.GetCurrent()?.Description);
            return Task.CompletedTask;
        }
    }
}
