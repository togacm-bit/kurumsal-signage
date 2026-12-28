using System.Net;
using System.Text.Json;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.IntegrationTests.Fixtures;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class WeatherGeocodingTests : IdentityTestBase
{
    private const string LocationsUrl = "/api/signage/weather/locations";
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);

    public WeatherGeocodingTests(PostgresFixture postgres) : base(postgres)
    {
    }

    private async Task<HttpClient> CreateAdminAtNowAsync()
    {
        Clock.Set(Now);
        Factory.WeatherSettings = new Dictionary<string, string?>
        {
            ["Weather:BaseAddress"] = "https://weather.test/v1/forecast",
            ["Weather:GeocodingBaseAddress"] = "https://geocoding.test/v1/search",
            ["Weather:RefreshIntervalMinutes"] = "30"
        };
        Factory.WeatherProvider = new TestWeatherProvider();
        return await CreateAdminClientAsync();
    }

    [Fact]
    public async Task Search_ReturnsResults_AndValidatesQueryAndPermissions()
    {
        Clock.Set(Now);
        Factory.WeatherSettings = new Dictionary<string, string?>
        {
            ["Weather:BaseAddress"] = "https://weather.test/v1/forecast",
            ["Weather:GeocodingBaseAddress"] = "https://geocoding.test/v1/search",
            ["Weather:RefreshIntervalMinutes"] = "30"
        };
        Factory.WeatherProvider = new TestWeatherProvider();
        var geocoding = new TestGeocodingProvider();
        geocoding.SetHandler(query =>
            query == "İstanbul"
                ? new[]
                {
                    new WeatherGeocodingResult("İstanbul", "İstanbul", "Türkiye", 41.0083, 28.9784),
                    new WeatherGeocodingResult("İstanbul", "İstanbul", "Türkiye", 41.01, 28.95)
                }
                : []);
        Factory.GeocodingProvider = geocoding;
        var admin = await CreateAdminClientAsync();
        var (viewer, _) = await CreateActiveUserAsync(admin, "viewer-geocode", UserRole.Viewer);
        var (participant, _) = await CreateActiveUserAsync(admin, "participant-geocode", UserRole.Participant);

        using (var shortQuery = await admin.GetAsync($"{LocationsUrl}?query=a"))
        {
            Assert.Equal(HttpStatusCode.BadRequest, shortQuery.StatusCode);
            using var problem = JsonDocument.Parse(await shortQuery.Content.ReadAsStringAsync());
            Assert.False(string.IsNullOrWhiteSpace(problem.RootElement.GetProperty("title").GetString()));
        }

        using (var longQuery = await admin.GetAsync($"{LocationsUrl}?query={new string('a', 81)}"))
        {
            Assert.Equal(HttpStatusCode.BadRequest, longQuery.StatusCode);
        }

        using (var viewerSearch = await viewer.GetAsync($"{LocationsUrl}?query=İstanbul"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, viewerSearch.StatusCode);
        }

        using (var participantSearch = await participant.GetAsync($"{LocationsUrl}?query=İstanbul"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, participantSearch.StatusCode);
        }

        var anonymous = await CreateClientAndWaitAsync();
        using (var anonymousSearch = await anonymous.GetAsync($"{LocationsUrl}?query=İstanbul"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonymousSearch.StatusCode);
        }

        using var response = await admin.GetAsync($"{LocationsUrl}?query={Uri.EscapeDataString("İstanbul")}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var results = json.RootElement.GetProperty("results");
        Assert.Equal(JsonValueKind.Array, results.ValueKind);
        Assert.Equal(2, results.GetArrayLength());
        var first = results[0];
        Assert.Equal("İstanbul", first.GetProperty("name").GetString());
        Assert.Equal("İstanbul", first.GetProperty("region").GetString());
        Assert.Equal("Türkiye", first.GetProperty("country").GetString());
        Assert.Equal(41.0083, first.GetProperty("latitude").GetDouble(), 4);
        Assert.Equal(28.9784, first.GetProperty("longitude").GetDouble(), 4);
        Assert.Equal(["İstanbul"], geocoding.Queries);
    }

    [Fact]
    public async Task Search_WhenGeocodingUnavailable_ReturnsTurkishErrorAndSavesNothing()
    {
        Clock.Set(Now);
        Factory.WeatherSettings = new Dictionary<string, string?>
        {
            ["Weather:BaseAddress"] = "https://weather.test/v1/forecast",
            ["Weather:GeocodingBaseAddress"] = "",
            ["Weather:RefreshIntervalMinutes"] = "30"
        };
        Factory.WeatherProvider = new TestWeatherProvider();
        var admin = await CreateAdminClientAsync();
        var (viewer, _) = await CreateActiveUserAsync(admin, "viewer-geocode-unavailable", UserRole.Viewer);

        var before = await admin.GetAsync("/api/signage/weather/settings");
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);

        using var search = await admin.GetAsync($"{LocationsUrl}?query=İstanbul");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, search.StatusCode);
        using var problem = JsonDocument.Parse(await search.Content.ReadAsStringAsync());
        Assert.Equal(
            "Konum araması şu an yapılamadı. Lütfen daha sonra tekrar deneyin.",
            problem.RootElement.GetProperty("title").GetString());

        using var after = await admin.GetAsync("/api/signage/weather/settings");
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
        using var settings = JsonDocument.Parse(await after.Content.ReadAsStringAsync());
        Assert.Equal(JsonValueKind.Null, settings.RootElement.GetProperty("location").ValueKind);

        using var screen = await viewer.GetAsync("/api/signage/screen");
        Assert.Equal(HttpStatusCode.OK, screen.StatusCode);
    }
}
