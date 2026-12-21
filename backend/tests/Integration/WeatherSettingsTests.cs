using System.Net;
using System.Text;
using System.Text.Json;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Signage;
using KurumsalSignage.Infrastructure.Weather;
using KurumsalSignage.IntegrationTests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class WeatherSettingsTests : IdentityTestBase
{
    private const string ScreenUrl = "/api/signage/screen";
    private const string WeatherSettingsUrl = "/api/signage/weather/settings";

    private static readonly DateTimeOffset Now = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);

    public WeatherSettingsTests(PostgresFixture postgres) : base(postgres)
    {
    }

    private static Dictionary<string, string?> ValidWeatherSettings() => new()
    {
        ["Weather:BaseAddress"] = "https://weather.test/v1/forecast",
        ["Weather:Latitude"] = "41.0083",
        ["Weather:Longitude"] = "28.9784",
        ["Weather:RefreshIntervalMinutes"] = "30"
    };

    private static WeatherReading FullReading() => new(
        "Parçalı bulutlu",
        13,
        ApparentTemperatureC: 14.6,
        RelativeHumidityPercent: 47.6,
        WindSpeedKmh: 12.4,
        WindDirectionDegrees: 300,
        PrecipitationMm: 0.5);

    private async Task<HttpClient> CreateAdminAtNowAsync(TestWeatherProvider? provider = null)
    {
        Clock.Set(Now);
        Factory.WeatherSettings = ValidWeatherSettings();
        Factory.WeatherProvider = provider ?? new TestWeatherProvider();
        var admin = await CreateAdminClientAsync();
        var cache = Factory.Services.GetRequiredService<WeatherCache>();
        cache.Update(FullReading(), Now);
        return admin;
    }

    private static async Task<HttpResponseMessage> PutDetailsAsync(HttpClient client, string[] details)
    {
        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(client);
        return await SignageApiFactory.SendJsonAsync(
            client,
            HttpMethod.Put,
            WeatherSettingsUrl,
            new { details },
            token);
    }

    private static async Task<HttpResponseMessage> RawPutAsync(
        HttpClient client,
        string rawBody,
        bool includeAntiforgeryToken = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, WeatherSettingsUrl)
        {
            Content = new StringContent(rawBody, Encoding.UTF8, "application/json")
        };
        if (includeAntiforgeryToken)
        {
            var token = await SignageApiFactory.GetAntiforgeryTokenAsync(client);
            request.Headers.Add("X-XSRF-TOKEN", token);
        }

        return await client.SendAsync(request);
    }

    private static async Task<JsonDocument> GetJsonAsync(HttpClient client, string url, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var response = await client.GetAsync(url);
        Assert.Equal(expected, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    private static async Task<JsonDocument> GetWeatherSettingsAsync(HttpClient client)
    {
        using var response = await client.GetAsync(WeatherSettingsUrl);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    private static string[] DetailsOf(JsonDocument document) =>
        document.RootElement.GetProperty("details").EnumerateArray().Select(item => item.GetString()!).ToArray();

    private async Task<long> CountAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    [Fact]
    public async Task WeatherSettings_ManagerCanReadAndWrite_OtherRolesForbidden_AnonymousRejected()
    {
        var admin = await CreateAdminAtNowAsync();
        var (specialist, _) = await CreateActiveUserAsync(admin, "isg-weather", UserRole.SafetySpecialist);
        var (viewer, _) = await CreateActiveUserAsync(admin, "viewer-weather", UserRole.Viewer);
        var (participant, _) = await CreateActiveUserAsync(admin, "participant-weather", UserRole.Participant);

        using (var initial = await GetWeatherSettingsAsync(admin))
        {
            Assert.Empty(DetailsOf(initial));
        }

        using (var saved = await PutDetailsAsync(admin, ["humidity", "feels-like"]))
        {
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            using var json = JsonDocument.Parse(await saved.Content.ReadAsStringAsync());
            Assert.Equal(["feels-like", "humidity"], DetailsOf(json));
        }

        using (var readBack = await GetWeatherSettingsAsync(admin))
        {
            Assert.Equal(["feels-like", "humidity"], DetailsOf(readBack));
        }

        using (var specialistSave = await PutDetailsAsync(specialist, ["wind-speed"]))
        {
            Assert.Equal(HttpStatusCode.OK, specialistSave.StatusCode);
        }

        using (var specialistRead = await GetWeatherSettingsAsync(specialist))
        {
            Assert.Equal(["wind-speed"], DetailsOf(specialistRead));
        }

        using (var viewerGet = await viewer.GetAsync(WeatherSettingsUrl))
        {
            Assert.Equal(HttpStatusCode.Forbidden, viewerGet.StatusCode);
        }

        using (var viewerPut = await PutDetailsAsync(viewer, ["humidity"]))
        {
            Assert.Equal(HttpStatusCode.Forbidden, viewerPut.StatusCode);
        }

        using (var participantGet = await participant.GetAsync(WeatherSettingsUrl))
        {
            Assert.Equal(HttpStatusCode.Forbidden, participantGet.StatusCode);
        }

        using (var participantPut = await PutDetailsAsync(participant, ["humidity"]))
        {
            Assert.Equal(HttpStatusCode.Forbidden, participantPut.StatusCode);
        }

        var anonymous = await CreateClientAndWaitAsync();
        using (var anonGet = await anonymous.GetAsync(WeatherSettingsUrl))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonGet.StatusCode);
        }

        using (var anonPut = await SignageApiFactory.SendJsonAsync(
                   anonymous, HttpMethod.Put, WeatherSettingsUrl, new { details = new[] { "humidity" } }, null))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonPut.StatusCode);
        }
    }

    [Fact]
    public async Task PutWeatherSettings_RequiresAntiforgeryToken()
    {
        var admin = await CreateAdminAtNowAsync();

        using (var withoutToken = await RawPutAsync(admin, """{"details":["humidity"]}""", includeAntiforgeryToken: false))
        {
            Assert.Equal(HttpStatusCode.BadRequest, withoutToken.StatusCode);
            using var problem = JsonDocument.Parse(await withoutToken.Content.ReadAsStringAsync());
            Assert.Equal("İstek doğrulanamadı.", problem.RootElement.GetProperty("title").GetString());
        }

        using (var unchanged = await GetWeatherSettingsAsync(admin))
        {
            Assert.Empty(DetailsOf(unchanged));
        }

        using (var withToken = await PutDetailsAsync(admin, ["humidity"]))
        {
            Assert.Equal(HttpStatusCode.OK, withToken.StatusCode);
        }
    }

    [Fact]
    public async Task PutWeatherSettings_RejectsUnknownDetailAndSavesNothing()
    {
        var admin = await CreateAdminAtNowAsync();
        using (var initial = await PutDetailsAsync(admin, ["humidity"]))
        {
            Assert.Equal(HttpStatusCode.OK, initial.StatusCode);
        }

        using (var unknown = await PutDetailsAsync(admin, ["humidity", "uv-index"]))
        {
            Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
            using var problem = JsonDocument.Parse(await unknown.Content.ReadAsStringAsync());
            Assert.Equal("Geçersiz hava durumu detayı.", problem.RootElement.GetProperty("title").GetString());
        }

        using (var unchanged = await GetWeatherSettingsAsync(admin))
        {
            Assert.Equal(["humidity"], DetailsOf(unchanged));
        }

        // Tekilleştirme ve boş liste geçerlidir.
        using (var deduplicated = await PutDetailsAsync(admin, ["precipitation", "feels-like", "precipitation"]))
        {
            Assert.Equal(HttpStatusCode.OK, deduplicated.StatusCode);
            using var json = JsonDocument.Parse(await deduplicated.Content.ReadAsStringAsync());
            Assert.Equal(["feels-like", "precipitation"], DetailsOf(json));
        }

        using (var empty = await PutDetailsAsync(admin, []))
        {
            Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
            using var json = JsonDocument.Parse(await empty.Content.ReadAsStringAsync());
            Assert.Empty(DetailsOf(json));
        }
    }

    [Fact]
    public async Task PutWeatherSettings_MalformedBody_ReturnsTurkish400()
    {
        var admin = await CreateAdminAtNowAsync();
        var malformedBodies = new[]
        {
            "{not-json",
            "",
            "[]",
            "{}",
            """{"details":"humidity"}""",
            """{"details":null}""",
            """{"details":[123]}""",
            """{"details":["humidity",null]}"""
        };

        foreach (var body in malformedBodies)
        {
            using var response = await RawPutAsync(admin, body);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("Geçersiz istek.", problem.RootElement.GetProperty("title").GetString());
        }

        using var unchanged = await GetWeatherSettingsAsync(admin);
        Assert.Empty(DetailsOf(unchanged));
    }

    [Fact]
    public async Task WeatherSettings_SaveAndSurviveRestart()
    {
        var admin = await CreateAdminAtNowAsync();

        using (var saved = await PutDetailsAsync(admin, ["precipitation", "wind-direction", "feels-like"]))
        {
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        }

        await using var restarted = new SignageApiFactory(ConnectionString);
        restarted.Clock.Set(Now.AddMinutes(5));
        var restartedAdmin = restarted.CreateApiClient();
        await restarted.WaitForIdentityReadyAsync();
        using var login = await SignageApiFactory.LoginAsync(
            restartedAdmin, SignageApiFactory.AdminUsername, "admin-new-pass-123");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var reloaded = await GetWeatherSettingsAsync(restartedAdmin);
        Assert.Equal(["feels-like", "wind-direction", "precipitation"], DetailsOf(reloaded));
    }

    [Fact]
    public async Task ScreenPayload_IncludesSelectedDetailsInFixedOrder()
    {
        var admin = await CreateAdminAtNowAsync();
        var (viewer, _) = await CreateActiveUserAsync(admin, "viewer-details", UserRole.Viewer);
        var (participant, _) = await CreateActiveUserAsync(admin, "participant-details", UserRole.Participant);
        var (specialist, _) = await CreateActiveUserAsync(admin, "isg-details", UserRole.SafetySpecialist);

        using (var saved = await PutDetailsAsync(admin, [
                   "precipitation", "wind-direction", "wind-speed", "humidity", "feels-like"
               ]))
        {
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        }

        foreach (var client in new[] { viewer, participant, specialist, admin })
        {
            using var screen = await GetJsonAsync(client, ScreenUrl);
            var weather = screen.RootElement.GetProperty("weather");
            Assert.Equal("Parçalı bulutlu", weather.GetProperty("description").GetString());
            Assert.Equal(13, weather.GetProperty("temperatureC").GetInt32());
            var details = weather.GetProperty("details").EnumerateArray().ToList();
            Assert.Equal(5, details.Count);
            Assert.Equal(
                [
                    ("feels-like", "Hissedilen", "15°C"),
                    ("humidity", "Nem", "%48"),
                    ("wind-speed", "Rüzgâr", "12 km/sa"),
                    ("wind-direction", "Rüzgâr yönü", "KB"),
                    ("precipitation", "Yağış", "0,5 mm")
                ],
                details.Select(item => (
                    item.GetProperty("key").GetString()!,
                    item.GetProperty("label").GetString()!,
                    item.GetProperty("value").GetString()!)).ToArray());
        }
    }

    [Fact]
    public async Task ScreenPayload_ReflectsSavedSelectionImmediately()
    {
        var admin = await CreateAdminAtNowAsync();
        var (viewer, _) = await CreateActiveUserAsync(admin, "viewer-reflect", UserRole.Viewer);

        using (var before = await GetJsonAsync(viewer, ScreenUrl))
        {
            var weather = before.RootElement.GetProperty("weather");
            Assert.Equal(JsonValueKind.Object, weather.ValueKind);
            Assert.Empty(weather.GetProperty("details").EnumerateArray());
        }

        using (var saved = await PutDetailsAsync(admin, ["humidity", "precipitation"]))
        {
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        }

        using (var after = await GetJsonAsync(viewer, ScreenUrl))
        {
            var details = after.RootElement.GetProperty("weather").GetProperty("details");
            Assert.Equal(["Nem", "Yağış"], details.EnumerateArray().Select(item => item.GetProperty("label").GetString()!).ToArray());
        }

        using (var cleared = await PutDetailsAsync(admin, []))
        {
            Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        }

        using (var afterClear = await GetJsonAsync(viewer, ScreenUrl))
        {
            Assert.Empty(afterClear.RootElement.GetProperty("weather").GetProperty("details").EnumerateArray());
        }
    }

    [Fact]
    public async Task WeatherOperations_AreReadOnlyForDataAndAuditAndTriggerNoUpstreamFetch()
    {
        var provider = new TestWeatherProvider();
        provider.SetDefault(_ => Task.FromResult<WeatherReading?>(FullReading()));
        var admin = await CreateAdminAtNowAsync(provider);
        var (viewer, _) = await CreateActiveUserAsync(admin, "viewer-readonly", UserRole.Viewer);

        // Başlangıç çekimi tamamlanana kadar bekle; işlemlerin sayacı artırmadığını doğrula.
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (provider.CallCount < 1 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }

        Assert.True(provider.CallCount >= 1);
        var callsBefore = provider.CallCount;

        var before = new Dictionary<string, long>
        {
            ["audit_logs"] = await CountAsync("SELECT count(*) FROM audit_logs"),
            ["training_sessions"] = await CountAsync("SELECT count(*) FROM training_sessions"),
            ["quiz_live_sessions"] = await CountAsync("SELECT count(*) FROM quiz_live_sessions"),
            ["signage_contents"] = await CountAsync("SELECT count(*) FROM signage_contents")
        };

        using (var _ = await GetJsonAsync(viewer, ScreenUrl))
        {
        }

        using (var _ = await GetWeatherSettingsAsync(admin))
        {
        }

        using (var _ = await PutDetailsAsync(admin, ["humidity", "wind-direction"]))
        {
        }

        using (var _ = await GetJsonAsync(viewer, ScreenUrl))
        {
        }

        foreach (var (table, count) in before)
        {
            Assert.Equal(count, await CountAsync($"SELECT count(*) FROM {table}"));
        }

        Assert.Equal(callsBefore, provider.CallCount);
    }
}
