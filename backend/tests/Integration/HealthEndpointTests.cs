using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Testcontainers.PostgreSql;

namespace KurumsalSignage.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class HealthEndpointTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("kurumsal_signage_test")
        .WithUsername("postgres")
        .WithPassword("postgres")
        .Build();

    public Task InitializeAsync() => _postgres.StartAsync();

    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    [Fact]
    public async Task GetHealth_ReturnsHealthy_WhenDatabaseIsReachable()
    {
        await using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:Default"] = _postgres.GetConnectionString(),
                        ["Identity:BootstrapAdmin:Username"] = "admin",
                        ["Identity:BootstrapAdmin:DisplayName"] = "Sistem Yöneticisi",
                        ["Identity:BootstrapAdmin:InitialPassword"] = "admin-pass-123",
                        ["RateLimiting:Login:PermitLimit"] = "10000"
                    });
                });
            });

        using var client = factory.CreateClient();
        using var response = await WaitForHealthyResponseAsync(client, TimeSpan.FromSeconds(60));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("healthy", payload.GetProperty("status").GetString());
        Assert.True(payload.TryGetProperty("timestampUtc", out var timestampProperty));
        var timestampText = timestampProperty.GetString();
        Assert.NotNull(timestampText);
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d+)?(Z|\+00:00)$", timestampText);
        Assert.True(
            DateTimeOffset.TryParse(timestampText, CultureInfo.InvariantCulture, DateTimeStyles.None, out var timestamp),
            $"timestampUtc is not a valid ISO-8601 timestamp: {timestampText}");
        Assert.Equal(TimeSpan.Zero, timestamp.Offset);
    }

    [Fact]
    public async Task GetHealth_Returns503ProblemDetails_WhenDatabaseIsUnreachable()
    {
        await using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:Default"] = "Host=127.0.0.1;Port=1;Database=invalid;Username=invalid;Password=invalid;Timeout=1",
                        ["Identity:BootstrapAdmin:Username"] = "admin",
                        ["Identity:BootstrapAdmin:DisplayName"] = "Sistem Yöneticisi",
                        ["Identity:BootstrapAdmin:InitialPassword"] = "admin-pass-123",
                        ["RateLimiting:Login:PermitLimit"] = "10000"
                    });
                });
            });

        using var client = factory.CreateClient();
        var response = await client.GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        var payload = JsonDocument.Parse(body).RootElement;
        Assert.Equal("Sistem geçici olarak kullanılamıyor", payload.GetProperty("title").GetString());
        Assert.Equal("Veri deposuna şu anda erişilemiyor.", payload.GetProperty("detail").GetString());
        Assert.DoesNotContain("Npgsql", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Exception", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("stackTrace", body, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<HttpResponseMessage> WaitForHealthyResponseAsync(HttpClient client, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var response = await client.GetAsync("/api/health");
            if (response.StatusCode == HttpStatusCode.OK)
            {
                return response;
            }

            response.Dispose();
            await Task.Delay(200);
        }

        throw new TimeoutException("Health endpoint did not become healthy in time.");
    }
}
