using System.Net;
using System.Text.Json;
using KurumsalSignage.Api.Startup;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using Testcontainers.PostgreSql;

namespace KurumsalSignage.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class HealthReadinessTests : IAsyncLifetime
{
    private const string InitializationFailureCategory = "KurumsalSignage.Api.Startup.DatabaseInitializer";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("kurumsal_signage_test")
        .WithUsername("postgres")
        .WithPassword("postgres")
        .Build();

    public Task InitializeAsync() => _postgres.StartAsync();

    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    [Fact]
    public async Task GetHealth_Returns503NotReady_WhenInitializerHasNotCompleted()
    {
        await using var factory = CreateFactory(configureServices: services =>
        {
            var descriptor = services.Single(candidate =>
                candidate.ServiceType == typeof(IHostedService)
                && candidate.ImplementationType == typeof(DatabaseInitializer));
            services.Remove(descriptor);
        });

        using var client = factory.CreateClient();
        var response = await client.GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        using var payload = JsonDocument.Parse(body);
        Assert.Equal("Sistem henüz hazır değil.", payload.RootElement.GetProperty("title").GetString());
        Assert.Equal("Veri deposu başlatma işlemi tamamlanmadı.", payload.RootElement.GetProperty("detail").GetString());
        Assert.DoesNotContain("Exception", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Npgsql", body, StringComparison.Ordinal);
        Assert.DoesNotContain("stackTrace", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetHealth_StaysNotReadyWhileMigrationFails_ThenBecomesHealthyAfterRetry()
    {
        await ExecuteSqlAsync("CREATE TABLE \"__EFMigrationsHistory\" (\"Bogus\" integer);");
        var logCollector = new InitializerErrorLogCollector();
        await using var factory = CreateFactory(configureLogging: logging => logging.AddProvider(logCollector));
        using var client = factory.CreateClient();

        await logCollector.WaitForErrorAsync(TimeSpan.FromSeconds(30));

        var notReady = await client.GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, notReady.StatusCode);
        Assert.Equal("application/problem+json", notReady.Content.Headers.ContentType?.MediaType);
        var notReadyBody = await notReady.Content.ReadAsStringAsync();
        using (var payload = JsonDocument.Parse(notReadyBody))
        {
            Assert.Equal("Sistem henüz hazır değil.", payload.RootElement.GetProperty("title").GetString());
            Assert.Equal("Veri deposu başlatma işlemi tamamlanmadı.", payload.RootElement.GetProperty("detail").GetString());
        }

        Assert.DoesNotContain("PostgresException", notReadyBody, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", notReadyBody, StringComparison.Ordinal);
        Assert.DoesNotContain("stackTrace", notReadyBody, StringComparison.OrdinalIgnoreCase);

        await ExecuteSqlAsync("DROP TABLE \"__EFMigrationsHistory\";");

        var healthy = await WaitForHealthyAsync(client, TimeSpan.FromSeconds(60));
        Assert.Equal("healthy", healthy.GetProperty("status").GetString());
        Assert.True(healthy.TryGetProperty("timestampUtc", out _));

        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM users WHERE username = 'admin'",
            connection);
        Assert.True(Convert.ToInt64(await command.ExecuteScalarAsync()) > 0);
    }

    private WebApplicationFactory<Program> CreateFactory(
        Action<IServiceCollection>? configureServices = null,
        Action<ILoggingBuilder>? configureLogging = null)
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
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

                if (configureServices is not null)
                {
                    builder.ConfigureTestServices(configureServices);
                }

                if (configureLogging is not null)
                {
                    builder.ConfigureLogging(configureLogging);
                }
            });
    }

    private async Task ExecuteSqlAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<JsonElement> WaitForHealthyAsync(HttpClient client, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            using var response = await client.GetAsync("/api/health");
            if (response.StatusCode == HttpStatusCode.OK)
            {
                var body = await response.Content.ReadAsStringAsync();
                using var document = JsonDocument.Parse(body);
                return document.RootElement.Clone();
            }

            await Task.Delay(200);
        }

        throw new TimeoutException("Health endpoint did not become healthy in time.");
    }

    private sealed class InitializerErrorLogCollector : ILoggerProvider
    {
        private readonly TaskCompletionSource _errorLogged = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ILogger CreateLogger(string categoryName) => new CollectorLogger(this, categoryName);

        public void Dispose()
        {
        }

        public Task WaitForErrorAsync(TimeSpan timeout) => _errorLogged.Task.WaitAsync(timeout);

        private sealed class CollectorLogger(InitializerErrorLogCollector owner, string categoryName) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (logLevel == LogLevel.Error && categoryName == InitializationFailureCategory)
                {
                    owner._errorLogged.TrySetResult();
                }
            }
        }
    }
}
