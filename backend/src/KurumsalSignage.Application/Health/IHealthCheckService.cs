namespace KurumsalSignage.Application.Health;

/// <summary>
/// Checks whether the application and its primary data store are reachable.
/// </summary>
public interface IHealthCheckService
{
    Task<HealthStatusDto> CheckAsync(CancellationToken cancellationToken);
}
