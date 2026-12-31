using System.Net;
using System.Text;
using System.Text.Json;
using KurumsalSignage.Api.Startup;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Application.Signage.Abstractions;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Signage;
using KurumsalSignage.Infrastructure.Weather;
using KurumsalSignage.IntegrationTests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class WeatherLocationSettingsTests : IdentityTestBase
{
    private const string WeatherSettingsUrl = "/api/signage/weather/settings";
    private const string ScreenUrl = "/api/signage/screen";
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);

    private readonly RecordingScreenNotifier _screenNotifier = new();
    private bool _fastWeatherLoop;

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

                // B-51: periyodik yeniden denemeyi 30 dakika beklemeden kanıtlamak için bu testte
                // hosted refresh servisi kısa gecikmeli sürümle değiştirilir.
                if (_fastWeatherLoop)
                {
                    var refreshService = services.FirstOrDefault(descriptor =>
                        descriptor.ServiceType == typeof(IHostedService)
                        && descriptor.ImplementationType == typeof(WeatherRefreshService));
                    if (refreshService is not null)
                    {
                        services.Remove(refreshService);
                    }

                    services.AddHostedService<TestSpeedWeatherRefreshService>();
                }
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
        const string invalidRequestTitle = "Geçersiz istek.";
        const string invalidLocationTitle = "Geçersiz hava durumu konumu.";
        var invalidBodies = new (string Body, string ExpectedTitle)[]
        {
            ("""{"details":["wind-speed"],"location":{"name":"","latitude":41,"longitude":29}}""", invalidLocationTitle),
            ("{\"details\":[\"wind-speed\"],\"location\":{\"name\":\"" + longName + "\",\"latitude\":41,\"longitude\":29}}", invalidLocationTitle),
            ("""{"details":["wind-speed"],"location":{"name":"İstanbul","latitude":90.1,"longitude":29}}""", invalidLocationTitle),
            ("""{"details":["wind-speed"],"location":{"name":"İstanbul","latitude":41,"longitude":-180.1}}""", invalidLocationTitle),
            ("""{"details":["wind-speed"],"location":{"name":"İstanbul","latitude":"41","longitude":29}}""", invalidLocationTitle),
            ("""{"details":["wind-speed"],"location":{"name":"İstanbul","latitude":41}}""", invalidLocationTitle),
            ("""{"details":["wind-speed"],"location":"İstanbul"}""", invalidLocationTitle),
            ("""{"details":["wind-speed"],"location":[]}""", invalidLocationTitle),
            ("{", invalidRequestTitle),
            ("""{"details":"humidity"}""", invalidRequestTitle),
            ("""{"details":[1]}""", invalidRequestTitle),
            ("[]", invalidRequestTitle)
        };

        foreach (var (body, expectedTitle) in invalidBodies)
        {
            using var response = await RawPutAsync(admin, body);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(expectedTitle, problem.RootElement.GetProperty("title").GetString());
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
        _screenNotifier.Clear();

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
        await WaitUntilAsync(() => _screenNotifier.Snapshot().Length >= 2);
        Assert.Equal(new string?[] { null, "Açık" }, _screenNotifier.Snapshot().Take(2).ToArray());

        // Konumu temizle → ortam yedeği (41.0083, 28.9784) hemen çekilir; yayın yine önce boş önbellekle gelir.
        _screenNotifier.Clear();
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
        await WaitUntilAsync(() => _screenNotifier.Snapshot().Length >= 2);
        Assert.Equal(new string?[] { null, "Açık" }, _screenNotifier.Snapshot().Take(2).ToArray());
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

    [Fact]
    public async Task LocationChange_RefreshFailure_HidesWeather_KeepsLocation_AndPeriodicLoopRetries()
    {
        _fastWeatherLoop = true;
        var provider = new TestWeatherProvider();
        var failedRefresh = 0;
        provider.SetDefault(_ => Task.FromResult<WeatherReading?>(
            Volatile.Read(ref failedRefresh) != 0 ? null : new WeatherReading("Açık", 20)));
        var admin = await CreateAdminAtNowAsync(provider);
        var cache = Factory.Services.GetRequiredService<WeatherCache>();
        var (viewer, _) = await CreateActiveUserAsync(admin, "viewer-location-retry", UserRole.Viewer);

        await WaitUntilAsync(() => cache.GetCurrent()?.Description == "Açık");
        using (var before = await viewer.GetAsync(ScreenUrl))
        {
            using var json = await ReadJsonAsync(before);
            Assert.Equal(JsonValueKind.Object, json.RootElement.GetProperty("weather").ValueKind);
        }

        // Yeni konum kaydı sırasında sağlayıcı başarısız: önbellek temizlenir, widget gizli kalır.
        Volatile.Write(ref failedRefresh, 1);
        using (var saved = await PutAsync(admin, WeatherSettingsUrl, new
               {
                   details = Array.Empty<string>(),
                   location = Location("Ankara", 39.9334, 32.8597)
               }))
        {
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        }

        await WaitUntilAsync(() => provider.Requests.Any(request =>
            Math.Abs(request.Latitude - 39.9334) < 0.0001 && Math.Abs(request.Longitude - 32.8597) < 0.0001));
        // PUT tamamlandıktan ve başarısız yenileme denemesi görüldükten sonra yayın geçmişi sıfırlanır;
        // başarısız turlar yalnızca boş önbellek yayınlayabilir.
        _screenNotifier.Clear();
        Assert.Null(cache.GetCurrent());
        using (var hidden = await viewer.GetAsync(ScreenUrl))
        {
            using var json = await ReadJsonAsync(hidden);
            Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("weather").ValueKind);
        }
        Assert.DoesNotContain(_screenNotifier.Snapshot(), description => description is not null);

        // Kayıtlı konum korunur.
        using (var settings = await GetSettingsAsync(admin))
        {
            Assert.Equal("Ankara", settings.RootElement.GetProperty("location").GetProperty("name").GetString());
        }

        // Periyodik döngü yeniden dener; sağlayıcı düzelince yeni konumun havası yayınlanır ve widget döner.
        Volatile.Write(ref failedRefresh, 0);
        await WaitUntilAsync(() => _screenNotifier.Snapshot().Contains("Açık"));
        Assert.Equal("Açık", cache.GetCurrent()!.Description);
        Assert.Equal(39.9334, provider.Requests[^1].Latitude);
        Assert.Equal(32.8597, provider.Requests[^1].Longitude);

        using (var visible = await viewer.GetAsync(ScreenUrl))
        {
            using var json = await ReadJsonAsync(visible);
            var weather = json.RootElement.GetProperty("weather");
            Assert.Equal(JsonValueKind.Object, weather.ValueKind);
            Assert.Equal("Açık", weather.GetProperty("description").GetString());
        }
        using (var settingsAfter = await GetSettingsAsync(admin))
        {
            Assert.Equal("Ankara", settingsAfter.RootElement.GetProperty("location").GetProperty("name").GetString());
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
        private readonly object _gate = new();
        private readonly List<string?> _publishedWeather = new();
        private WeatherCache? _cache;

        public void Attach(WeatherCache cache) => _cache = cache;

        public string?[] Snapshot()
        {
            lock (_gate)
            {
                return _publishedWeather.ToArray();
            }
        }

        public void Clear()
        {
            lock (_gate)
            {
                _publishedWeather.Clear();
            }
        }

        public Task PublishChangedAsync(CancellationToken cancellationToken)
        {
            var description = _cache?.GetCurrent()?.Description;
            lock (_gate)
            {
                _publishedWeather.Add(description);
            }

            return Task.CompletedTask;
        }
    }
}

/// <summary>
/// B-51: periyodik hava durumu yenileme döngüsünü 30 dakika yerine kısa aralıkla koşturan test
/// hosted service'i; gerçek <see cref="WeatherRefreshService"/> ile aynı döngüyü, yalnız hızlı
/// gecikmeyle çalıştırır.
/// </summary>
internal sealed class TestSpeedWeatherRefreshService : BackgroundService
{
    private readonly WeatherRefreshLoop _loop;

    public TestSpeedWeatherRefreshService(WeatherRefreshLoop loop) => _loop = loop;

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        _loop.RunAsync(
            (_, cancellationToken) => Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken),
            stoppingToken);
}
