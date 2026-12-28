using System.Net.Http.Json;
using System.Text.Json;
using KurumsalSignage.Application.Signage.Abstractions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace KurumsalSignage.IntegrationTests.Fixtures;

public sealed class SignageApiFactory : WebApplicationFactory<Program>
{
    public const string AdminUsername = "admin";
    public const string AdminPassword = "admin-pass-123";
    public const string AdminDisplayName = "Sistem Yöneticisi";

    private readonly string _connectionString;
    private readonly string _storagePath =
        Path.Combine(Path.GetTempPath(), "ks-signage-tests", Guid.NewGuid().ToString("N"));
    private int _disposed;

    public SignageApiFactory(string connectionString) => _connectionString = connectionString;

    /// <summary>Bu fabrikaya ait benzersiz geçici içerik deposu dizini (web kökü dışında).</summary>
    public string StoragePath => _storagePath;

    public MutableTimeProvider Clock { get; } = new();

    public int LoginPermitLimit { get; init; } = 10_000;

    public bool OmitBootstrapAdmin { get; init; }

    public string? InvalidBootstrapPassword { get; init; }

    /// <summary>İlk istemci oluşturulmadan önce ayarlanan <c>Weather:*</c> yapılandırması.</summary>
    public Dictionary<string, string?>? WeatherSettings { get; set; }

    /// <summary>İlk istemci oluşturulmadan önce ayarlanan <c>Signage:*</c> yapılandırması (limit override'ı).</summary>
    public Dictionary<string, string?>? SignageSettings { get; set; }

    /// <summary>İlk istemci oluşturulmadan önce enjekte edilen sahte hava durumu sağlayıcısı.</summary>
    public TestWeatherProvider? WeatherProvider { get; set; }

    /// <summary>İlk istemci oluşturulmadan önce enjekte edilen sahte geocoding sağlayıcısı.</summary>
    public TestGeocodingProvider? GeocodingProvider { get; set; }

    /// <summary>İlk istemci oluşturulmadan önce ayarlanan <c>Training:Media:*</c> yapılandırması.</summary>
    public Dictionary<string, string?>? MediaSettings { get; set; }

    /// <summary>İlk istemci oluşturulmadan önce enjekte edilen sahte medya sunucusu.</summary>
    public FakeTrainingMediaServer? TrainingMediaServer { get; set; }

    /// <summary>Testlerin kendi servis değiştirmelerini (dekoratör vb.) kaydetmesi için kanca.</summary>
    public Action<IServiceCollection>? TestServices { get; init; }

    public HttpClient CreateApiClient() =>
        CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = false
        });

    public async Task WaitForIdentityReadyAsync()
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(60);
        while (DateTimeOffset.UtcNow < deadline)
        {
            try
            {
                await using var connection = new NpgsqlConnection(_connectionString);
                await connection.OpenAsync();
                await using var command = new NpgsqlCommand(
                    "SELECT count(*) FROM users WHERE role = 'Admin'",
                    connection);
                var count = Convert.ToInt64(await command.ExecuteScalarAsync());
                if (count > 0)
                {
                    return;
                }
            }
            catch (PostgresException)
            {
                // The schema is not there yet; the initializer is still migrating.
            }
            catch (NpgsqlException)
            {
                // The database is not accepting connections yet.
            }

            await Task.Delay(200);
        }

        throw new TimeoutException("Identity database did not become ready within 60 seconds.");
    }

    public static async Task<string> GetAntiforgeryTokenAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/auth/antiforgery");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("token").GetString()!;
    }

    public static async Task<HttpResponseMessage> SendJsonAsync(
        HttpClient client,
        HttpMethod method,
        string url,
        object? body,
        string? antiforgeryToken)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (antiforgeryToken is not null)
        {
            request.Headers.Add("X-XSRF-TOKEN", antiforgeryToken);
        }

        return await client.SendAsync(request);
    }

    public static async Task<HttpResponseMessage> LoginAsync(
        HttpClient client,
        string username,
        string password)
    {
        var token = await GetAntiforgeryTokenAsync(client);
        return await SendJsonAsync(
            client,
            HttpMethod.Post,
            "/api/auth/login",
            new { username, password },
            token);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            var values = new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = _connectionString,
                ["RateLimiting:Login:PermitLimit"] = LoginPermitLimit.ToString(),
                ["Signage:StoragePath"] = _storagePath
            };

            if (SignageSettings is not null)
            {
                foreach (var (key, value) in SignageSettings)
                {
                    values[key] = value;
                }
            }

            if (!OmitBootstrapAdmin)
            {
                values["Identity:BootstrapAdmin:Username"] = AdminUsername;
                values["Identity:BootstrapAdmin:DisplayName"] = AdminDisplayName;
                values["Identity:BootstrapAdmin:InitialPassword"] = InvalidBootstrapPassword ?? AdminPassword;
            }
            else
            {
                values["Identity:BootstrapAdmin:Username"] = string.Empty;
                values["Identity:BootstrapAdmin:DisplayName"] = string.Empty;
                values["Identity:BootstrapAdmin:InitialPassword"] = string.Empty;
            }

            if (WeatherSettings is not null)
            {
                foreach (var (key, value) in WeatherSettings)
                {
                    values[key] = value;
                }
            }

            if (MediaSettings is not null)
            {
                foreach (var (key, value) in MediaSettings)
                {
                    values[key] = value;
                }
            }

            configuration.AddInMemoryCollection(values);
        });

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);

            if (WeatherProvider is not null)
            {
                services.RemoveAll<IWeatherProvider>();
                services.AddSingleton<IWeatherProvider>(WeatherProvider);
            }

            if (GeocodingProvider is not null)
            {
                services.RemoveAll<IGeocodingProvider>();
                services.AddSingleton<IGeocodingProvider>(GeocodingProvider);
            }

            if (TrainingMediaServer is not null)
            {
                services.RemoveAll<KurumsalSignage.Application.Training.Abstractions.ITrainingMediaServer>();
                services.AddSingleton<KurumsalSignage.Application.Training.Abstractions.ITrainingMediaServer>(TrainingMediaServer);
            }

            TestServices?.Invoke(services);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            CleanupStorageDirectory();
        }
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        CleanupStorageDirectory();
    }

    private void CleanupStorageDirectory()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        try
        {
            if (Directory.Exists(_storagePath))
            {
                Directory.Delete(_storagePath, recursive: true);
            }
        }
        catch (IOException)
        {
            // Geçici dizin temizliği en iyi çabadır; test sonucunu değiştirmez.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
