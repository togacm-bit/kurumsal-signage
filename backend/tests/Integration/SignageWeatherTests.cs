using System.Net;
using System.Text.Json;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Signage;
using KurumsalSignage.Infrastructure.Weather;
using KurumsalSignage.IntegrationTests.Fixtures;
using Microsoft.Extensions.DependencyInjection;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class SignageWeatherTests : IdentityTestBase
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    public SignageWeatherTests(PostgresFixture postgres) : base(postgres)
    {
    }

    private static Dictionary<string, string?> ValidWeatherSettings() => new()
    {
        ["Weather:BaseAddress"] = "https://weather.test/v1/forecast",
        ["Weather:Latitude"] = "41.0083",
        ["Weather:Longitude"] = "28.9784",
        ["Weather:RefreshIntervalMinutes"] = "30"
    };

    [Fact]
    public async Task ScreenPayload_IncludesCachedWeather()
    {
        Clock.Set(Now);
        Factory.WeatherSettings = ValidWeatherSettings();
        Factory.WeatherProvider = new TestWeatherProvider();
        var admin = await CreateAdminClientAtFixedTimeAsync();

        var cache = Factory.Services.GetRequiredService<WeatherCache>();
        cache.Update(new WeatherReading("Parçalı bulutlu", 13), Now);

        using var response = await admin.GetAsync("/api/signage/screen");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        var weather = json.RootElement.GetProperty("weather");
        Assert.Equal(JsonValueKind.Object, weather.ValueKind);
        Assert.Equal("Parçalı bulutlu", weather.GetProperty("description").GetString());
        Assert.Equal(13, weather.GetProperty("temperatureC").GetInt32());
    }

    [Fact]
    public async Task HostedService_FetchesWeatherAtStartupAndScreenServesIt()
    {
        Clock.Set(Now);
        Factory.WeatherSettings = ValidWeatherSettings();
        var called = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var provider = new TestWeatherProvider();
        provider.SetDefault(_ =>
        {
            called.TrySetResult();
            return Task.FromResult<WeatherReading?>(new WeatherReading("Açık", 21));
        });
        Factory.WeatherProvider = provider;

        var admin = await CreateAdminClientAtFixedTimeAsync();
        await called.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var weather = await WaitForWeatherAsync(admin, "Açık");
        Assert.Equal(21, weather.GetProperty("temperatureC").GetInt32());
        Assert.True(provider.CallCount >= 1);
    }

    [Fact]
    public void WeatherHttpClient_HasTenSecondTimeout()
    {
        var httpClientFactory = Factory.Services.GetRequiredService<IHttpClientFactory>();

        using var client = httpClientFactory.CreateClient(OpenMeteoWeatherProvider.ClientName);

        Assert.Equal(TimeSpan.FromSeconds(10), client.Timeout);
    }

    [Fact]
    public void GeocodingHttpClient_HasTenSecondTimeout()
    {
        var httpClientFactory = Factory.Services.GetRequiredService<IHttpClientFactory>();

        using var client = httpClientFactory.CreateClient(OpenMeteoGeocodingProvider.ClientName);

        Assert.Equal(TimeSpan.FromSeconds(10), client.Timeout);
    }

    [Fact]
    public async Task ScreenEndpoint_DoesNotWaitForUpstreamFetch()
    {
        Clock.Set(Now);
        Factory.WeatherSettings = ValidWeatherSettings();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var provider = new TestWeatherProvider();
        provider.SetDefault(async cancellationToken =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return null;
        });
        Factory.WeatherProvider = provider;

        var admin = await CreateAdminClientAtFixedTimeAsync();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));

        using var response = await admin.GetAsync("/api/signage/screen").WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("weather").ValueKind);
    }

    [Fact]
    public async Task FirstFetchFailure_LeavesWeatherNull()
    {
        Clock.Set(Now);
        Factory.WeatherSettings = ValidWeatherSettings();
        var called = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var provider = new TestWeatherProvider();
        provider.SetDefault(_ =>
        {
            called.TrySetResult();
            return Task.FromException<WeatherReading?>(new HttpRequestException("upstream down"));
        });
        Factory.WeatherProvider = provider;

        var admin = await CreateAdminClientAtFixedTimeAsync();
        await called.Task.WaitAsync(TimeSpan.FromSeconds(10));

        using var response = await admin.GetAsync("/api/signage/screen");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("weather").ValueKind);
    }

    [Fact]
    public async Task InvalidWeatherConfiguration_ReturnsNullWeatherWithoutFailing()
    {
        Clock.Set(Now);
        Factory.WeatherSettings = new Dictionary<string, string?>
        {
            ["Weather:BaseAddress"] = "https://weather.test/v1/forecast",
            ["Weather:RefreshIntervalMinutes"] = "30"
        };
        var provider = new TestWeatherProvider();
        Factory.WeatherProvider = provider;

        var admin = await CreateAdminClientAtFixedTimeAsync();
        using var response = await admin.GetAsync("/api/signage/screen");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("weather").ValueKind);
        Assert.Equal(0, provider.CallCount);
    }

    [Fact]
    public async Task CachedWeather_HiddenAtTwoHourBoundary()
    {
        Clock.Set(Now);
        Factory.WeatherSettings = ValidWeatherSettings();
        Factory.WeatherProvider = new TestWeatherProvider();
        var admin = await CreateAdminClientAtFixedTimeAsync();
        var cache = Factory.Services.GetRequiredService<WeatherCache>();
        cache.Update(new WeatherReading("Açık", 22), Now);

        using (var first = await admin.GetAsync("/api/signage/screen"))
        {
            using var json = await ReadJsonAsync(first);
            Assert.Equal(JsonValueKind.Object, json.RootElement.GetProperty("weather").ValueKind);
        }

        Clock.Advance(TimeSpan.FromHours(2).Subtract(TimeSpan.FromSeconds(1)));
        using (var fresh = await admin.GetAsync("/api/signage/screen"))
        {
            using var json = await ReadJsonAsync(fresh);
            Assert.Equal(JsonValueKind.Object, json.RootElement.GetProperty("weather").ValueKind);
        }

        Clock.Advance(TimeSpan.FromSeconds(1));
        using (var stale = await admin.GetAsync("/api/signage/screen"))
        {
            using var json = await ReadJsonAsync(stale);
            Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("weather").ValueKind);
        }
    }

    [Theory]
    [InlineData(UserRole.Admin)]
    [InlineData(UserRole.SafetySpecialist)]
    [InlineData(UserRole.Viewer)]
    [InlineData(UserRole.Participant)]
    public async Task ScreenPayload_IncludesWeatherForEveryAuthenticatedRole(UserRole role)
    {
        Clock.Set(Now);
        Factory.WeatherSettings = ValidWeatherSettings();
        Factory.WeatherProvider = new TestWeatherProvider();
        var admin = await CreateAdminClientAtFixedTimeAsync();
        var cache = Factory.Services.GetRequiredService<WeatherCache>();
        cache.Update(new WeatherReading("Yağmurlu", 12), Now);

        var client = admin;
        if (role != UserRole.Admin)
        {
            var (userClient, _) = await CreateActiveUserAsync(admin, $"weather-role-{role}", role);
            client = userClient;
        }

        using var response = await client.GetAsync("/api/signage/screen");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        var weather = json.RootElement.GetProperty("weather");
        Assert.Equal("Yağmurlu", weather.GetProperty("description").GetString());
        Assert.Equal(12, weather.GetProperty("temperatureC").GetInt32());
    }

    private async Task<HttpClient> CreateAdminClientAtFixedTimeAsync()
    {
        Clock.Set(Now);
        return await CreateAdminClientAsync();
    }

    private static async Task<JsonElement> WaitForWeatherAsync(HttpClient client, string description)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            using var response = await client.GetAsync("/api/signage/screen");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var json = await ReadJsonAsync(response);
            var weather = json.RootElement.GetProperty("weather");
            if (weather.ValueKind == JsonValueKind.Object
                && weather.GetProperty("description").GetString() == description)
            {
                return weather.Clone();
            }

            await Task.Delay(25);
        }

        throw new TimeoutException("Weather did not appear in the screen payload in time.");
    }
}
