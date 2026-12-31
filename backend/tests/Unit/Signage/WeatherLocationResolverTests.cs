using KurumsalSignage.Application.Signage;
using KurumsalSignage.Application.Signage.Abstractions;
using KurumsalSignage.Domain.Signage;
using KurumsalSignage.Infrastructure.Weather;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace KurumsalSignage.UnitTests.Signage;

public sealed class WeatherLocationResolverTests
{
    private static WeatherLocationResolver CreateResolver(
        ISafetyCounterRepository repository,
        WeatherOptions options,
        ILogger<WeatherLocationResolver> logger)
    {
        var provider = new ServiceCollection()
            .AddSingleton(repository)
            .BuildServiceProvider();
        return new WeatherLocationResolver(
            provider.GetRequiredService<IServiceScopeFactory>(),
            options,
            logger);
    }

    private static WeatherOptions OptionsWithEnvironmentLocation() => new()
    {
        IsEnabled = true,
        BaseAddress = new Uri("https://weather.test/v1"),
        Location = new WeatherCoordinates(41.0083, 28.9784)
    };

    [Fact]
    public async Task GetCurrentAsync_WhenRepositoryThrows_ReturnsNullAndLogsWarning()
    {
        var repository = new FakeSettingsRepository(_ =>
            Task.FromException<SignageSettings?>(new InvalidOperationException("db down")));
        var logger = new CapturingLogger();
        var resolver = CreateResolver(repository, OptionsWithEnvironmentLocation(), logger);

        var location = await resolver.GetCurrentAsync(CancellationToken.None);

        // Plan 0034: DB hatasında ortam yedeğine düşülmez; null döner, uyarı loglanır, döngü yeniden dener.
        Assert.Null(location);
        Assert.Contains(logger.Entries, entry =>
            entry.Level == LogLevel.Warning
            && entry.Message.Contains("Hava durumu konumu veritabanından okunamadı.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GetCurrentAsync_WithoutStoredLocation_FallsBackToEnvironmentLocation()
    {
        var repository = new FakeSettingsRepository(_ => Task.FromResult<SignageSettings?>(null));
        var logger = new CapturingLogger();
        var resolver = CreateResolver(repository, OptionsWithEnvironmentLocation(), logger);

        var location = await resolver.GetCurrentAsync(CancellationToken.None);

        Assert.NotNull(location);
        Assert.Equal(41.0083, location!.Latitude);
        Assert.Equal(28.9784, location.Longitude);
        Assert.Empty(logger.Entries);
    }

    private sealed class FakeSettingsRepository(Func<CancellationToken, Task<SignageSettings?>> findSettings)
        : ISafetyCounterRepository
    {
        public Task<SignageSettings?> FindSettingsAsync(CancellationToken cancellationToken) =>
            findSettings(cancellationToken);

        public void AddSettings(SignageSettings settings) => throw new NotSupportedException();

        public Task AddAccidentAsync(AccidentRecord record, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<AccidentRecord>> ListAccidentsAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<DateOnly?> FindLastAccidentDateAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class CapturingLogger : ILogger<WeatherLocationResolver>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }
}
