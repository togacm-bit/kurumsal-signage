namespace KurumsalSignage.Application.Health;

/// <summary>
/// Represents the current system and database health state.
/// </summary>
public sealed record HealthStatusDto(bool IsHealthy, string Status, DateTimeOffset TimestampUtc);
