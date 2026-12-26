using KurumsalSignage.Application.Health;
using Npgsql;

namespace KurumsalSignage.Infrastructure.Health;

/// <summary>
/// Verifies PostgreSQL connectivity by executing a lightweight probe query and reports whether
/// database migrations and the initial seed have completed.
/// </summary>
public sealed class PostgresHealthCheckService(
    string? connectionString,
    TimeProvider timeProvider,
    DatabaseInitializationState? initializationState = null) : IHealthCheckService
{
    public const string InitializingStatus = "initializing";

    public async Task<HealthStatusDto> CheckAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return new HealthStatusDto(false, "unhealthy", now);
        }

        try
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand("SELECT 1;", connection);
            await command.ExecuteScalarAsync(cancellationToken);
            if (initializationState is { IsReady: false })
            {
                return new HealthStatusDto(false, InitializingStatus, now);
            }

            return new HealthStatusDto(true, "healthy", now);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return new HealthStatusDto(false, "unhealthy", now);
        }
    }
}
