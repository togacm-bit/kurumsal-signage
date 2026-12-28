using System.Globalization;
using System.Net;
using System.Text;
using KurumsalSignage.Api.Startup;
using KurumsalSignage.Application.Health;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Domain.Signage;
using KurumsalSignage.Application.Signage.Abstractions;
using KurumsalSignage.Infrastructure.Weather;
using KurumsalSignage.IntegrationTests.Fixtures;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace KurumsalSignage.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class WeatherRefreshTests
{
    private static readonly WeatherCoordinates DefaultCoordinates = new(41.0083, 28.9784);

    private static WeatherOptions EnabledOptions(int intervalMinutes = 30) => new()
    {
        IsEnabled = true,
        BaseAddress = new Uri("https://weather.test/v1/forecast"),
        RefreshIntervalMinutes = intervalMinutes
    };

    private static DatabaseInitializationState ReadyState()
    {
        var state = new DatabaseInitializationState();
        state.MarkReady();
        return state;
    }

    private static MutableTimeProvider FixedClock()
    {
        var clock = new MutableTimeProvider();
        clock.Set(new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero));
        return clock;
    }

    [Fact]
    public async Task RefreshLoop_FetchesAtStartupAndEveryPeriod()
    {
        var provider = new TestWeatherProvider();
        provider.SetDefault(_ => Task.FromResult<WeatherReading?>(new WeatherReading("Açık", 20)));
        var clock = FixedClock();
        var cache = new WeatherCache(clock);
        var refresher = new WeatherRefresher(
            provider,
            new FixedLocationResolver(),
            cache,
            new RecordingScreenNotifier(),
            clock,
            NullLogger<WeatherRefresher>.Instance);
        var loop = new WeatherRefreshLoop(
            EnabledOptions(30),
            refresher,
            ReadyState(),
            NullLogger<WeatherRefreshLoop>.Instance);

        var delays = new List<TimeSpan>();
        using var cts = new CancellationTokenSource();
        await loop.RunAsync((delay, cancellationToken) =>
        {
            delays.Add(delay);
            if (delays.Count >= 2)
            {
                cts.Cancel();
                return Task.FromCanceled(cancellationToken);
            }

            return Task.CompletedTask;
        }, cts.Token);

        Assert.Equal(2, provider.CallCount);
        Assert.Equal(2, delays.Count);
        Assert.All(delays, delay => Assert.Equal(TimeSpan.FromMinutes(30), delay));
        Assert.Equal("Açık", cache.GetCurrent()!.Description);
    }

    [Fact]
    public async Task RefreshLoop_StopsPromptlyOnCancellation()
    {
        var provider = new TestWeatherProvider();
        provider.SetDefault(_ => Task.FromResult<WeatherReading?>(new WeatherReading("Açık", 20)));
        var clock = FixedClock();
        var cache = new WeatherCache(clock);
        var refresher = new WeatherRefresher(
            provider,
            new FixedLocationResolver(),
            cache,
            new RecordingScreenNotifier(),
            clock,
            NullLogger<WeatherRefresher>.Instance);
        var loop = new WeatherRefreshLoop(
            EnabledOptions(),
            refresher,
            ReadyState(),
            NullLogger<WeatherRefreshLoop>.Instance);

        using var cts = new CancellationTokenSource();
        await loop.RunAsync((_, cancellationToken) =>
        {
            cts.Cancel();
            return Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }, cts.Token).WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(1, provider.CallCount);
    }

    [Fact]
    public async Task InvalidConfiguration_DisablesWeatherAndLogsWithoutFetching()
    {
        var configuration = new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build();
        var options = WeatherOptions.FromConfiguration(configuration);
        Assert.False(options.IsEnabled);

        var provider = new TestWeatherProvider();
        provider.SetDefault(_ => throw new InvalidOperationException("devre disi olmaliydi"));
        var clock = FixedClock();
        var cache = new WeatherCache(clock);
        var refresher = new WeatherRefresher(
            provider,
            new FixedLocationResolver(),
            cache,
            new RecordingScreenNotifier(),
            clock,
            NullLogger<WeatherRefresher>.Instance);
        var logger = new CapturingLogger<WeatherRefreshLoop>();
        var loop = new WeatherRefreshLoop(options, refresher, ReadyState(), logger);

        var delays = 0;
        await loop.RunAsync((_, _) =>
        {
            delays++;
            return Task.CompletedTask;
        }, CancellationToken.None);

        Assert.Equal(0, provider.CallCount);
        Assert.Equal(0, delays);
        Assert.Contains(logger.Entries, entry =>
            entry.Level == LogLevel.Warning
            && entry.Message.Contains("Weather:BaseAddress", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WeatherCache_ConcurrentUpdatesAndReadsReturnConsistentReadings()
    {
        const int iterations = 200_000;
        var clock = FixedClock();
        var cache = new WeatherCache(clock);
        var clear = new WeatherReading("Açık", 20);
        var rainy = new WeatherReading("Yağmurlu", 14);
        cache.Update(clear, clock.GetUtcNow());
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var readers = Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
        {
            await start.Task.ConfigureAwait(false);
            var observed = 0;
            for (var i = 0; i < iterations; i++)
            {
                var current = cache.GetCurrent();
                if (current is null)
                {
                    continue;
                }

                observed++;
                var consistent =
                    (current.Description == clear.Description && current.TemperatureC == clear.TemperatureC)
                    || (current.Description == rainy.Description && current.TemperatureC == rainy.TemperatureC);
                Assert.True(
                    consistent,
                    $"Tutarsız okuma: {current.Description} / {current.TemperatureC}");
            }

            return observed;
        })).ToArray();

        var writer = Task.Run(async () =>
        {
            await start.Task.ConfigureAwait(false);
            for (var i = 0; i < iterations; i++)
            {
                cache.Update(i % 2 == 0 ? clear : rainy, clock.GetUtcNow());
            }
        });

        start.SetResult();
        await Task.WhenAll(readers.Append(writer));

        Assert.All(readers, reader => Assert.Equal(iterations, reader.Result));
    }

    [Fact]
    public async Task FailedRefresh_KeepsPreviousReadingAndRetriesNextPeriod()
    {
        var provider = new TestWeatherProvider();
        provider.Enqueue(new WeatherReading("Açık", 20));
        provider.EnqueueFailure(new TaskCanceledException("timeout", new TimeoutException()));
        provider.Enqueue((WeatherReading?)null);
        provider.Enqueue(new WeatherReading("Yağmurlu", 14));
        var clock = FixedClock();
        var cache = new WeatherCache(clock);
        var screenNotifier = new RecordingScreenNotifier();
        var refresher = new WeatherRefresher(
            provider,
            new FixedLocationResolver(),
            cache,
            screenNotifier,
            clock,
            NullLogger<WeatherRefresher>.Instance);
        var loop = new WeatherRefreshLoop(
            EnabledOptions(),
            refresher,
            ReadyState(),
            NullLogger<WeatherRefreshLoop>.Instance);

        var seenAfterEachRefresh = new List<string?>();
        using var cts = new CancellationTokenSource();
        await loop.RunAsync((_, cancellationToken) =>
        {
            seenAfterEachRefresh.Add(cache.GetCurrent()?.Description);
            if (seenAfterEachRefresh.Count >= 4)
            {
                cts.Cancel();
                return Task.FromCanceled(cancellationToken);
            }

            return Task.CompletedTask;
        }, cts.Token);

        Assert.Equal(4, provider.CallCount);
        Assert.Equal(new string?[] { "Açık", "Açık", "Açık", "Yağmurlu" }, seenAfterEachRefresh);
        Assert.Equal("Yağmurlu", cache.GetCurrent()!.Description);
        Assert.Equal(14, cache.GetCurrent()!.TemperatureC);
        // Yalnız başarılı iki okuma ekran değişti sinyali yayar; hata ve null okuma yaymaz (spec 0019 R-3).
        Assert.Equal(2, screenNotifier.Calls);
    }

    private sealed class FixedLocationResolver : IWeatherLocationResolver
    {
        public WeatherCoordinates? Location { get; set; } = DefaultCoordinates;

        public Task<WeatherCoordinates?> GetCurrentAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Location);
    }

    [Fact]
    public async Task RefreshLoop_SkipsFetchWithoutLocation_AndStaysAliveForNextPeriod()
    {
        var provider = new TestWeatherProvider();
        provider.SetDefault(_ => Task.FromResult<WeatherReading?>(new WeatherReading("Açık", 20)));
        var clock = FixedClock();
        var cache = new WeatherCache(clock);
        var resolver = new FixedLocationResolver { Location = null };
        var refresher = new WeatherRefresher(
            provider,
            resolver,
            cache,
            new RecordingScreenNotifier(),
            clock,
            NullLogger<WeatherRefresher>.Instance);
        var loop = new WeatherRefreshLoop(
            EnabledOptions(),
            refresher,
            ReadyState(),
            NullLogger<WeatherRefreshLoop>.Instance);

        var delays = new List<TimeSpan>();
        using var cts = new CancellationTokenSource();
        await loop.RunAsync((delay, cancellationToken) =>
        {
            delays.Add(delay);
            if (delays.Count == 1)
            {
                resolver.Location = DefaultCoordinates;
                return Task.CompletedTask;
            }

            cts.Cancel();
            return Task.FromCanceled(cancellationToken);
        }, cts.Token);

        Assert.Equal(2, delays.Count);
        Assert.Equal(TimeSpan.FromMinutes(30), delays[1]);
        Assert.Equal(1, provider.CallCount);
        Assert.Equal(DefaultCoordinates, Assert.Single(provider.Requests));
        Assert.Equal("Açık", cache.GetCurrent()!.Description);
    }

    [Fact]
    public async Task RefreshLoop_WaitsForDatabaseReadinessBeforeFetching()
    {
        var provider = new TestWeatherProvider();
        provider.SetDefault(_ => Task.FromResult<WeatherReading?>(new WeatherReading("Açık", 20)));
        var clock = FixedClock();
        var cache = new WeatherCache(clock);
        var refresher = new WeatherRefresher(
            provider,
            new FixedLocationResolver(),
            cache,
            new RecordingScreenNotifier(),
            clock,
            NullLogger<WeatherRefresher>.Instance);
        var state = new DatabaseInitializationState();
        var loop = new WeatherRefreshLoop(
            EnabledOptions(),
            refresher,
            state,
            NullLogger<WeatherRefreshLoop>.Instance);

        var delays = new List<TimeSpan>();
        using var cts = new CancellationTokenSource();
        await loop.RunAsync((delay, cancellationToken) =>
        {
            delays.Add(delay);
            if (delays.Count == 1)
            {
                Assert.Equal(0, provider.CallCount);
                state.MarkReady();
                return Task.CompletedTask;
            }

            cts.Cancel();
            return Task.FromCanceled(cancellationToken);
        }, cts.Token);

        Assert.Equal(WeatherRefreshLoop.ReadyPollDelay, delays[0]);
        Assert.Equal(1, provider.CallCount);
    }

    [Fact]
    public async Task Refresh_DiscardsInFlightOldLocationReading()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<WeatherReading?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var provider = new TestWeatherProvider();
        provider.Enqueue(_ =>
        {
            started.TrySetResult();
            return release.Task;
        });
        var clock = FixedClock();
        var cache = new WeatherCache(clock);
        var notifier = new RecordingScreenNotifier();
        var refresher = new WeatherRefresher(
            provider,
            new FixedLocationResolver(),
            cache,
            notifier,
            clock,
            NullLogger<WeatherRefresher>.Instance);

        var refresh = refresher.RefreshOnceAsync(CancellationToken.None);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        refresher.ClearCache();
        release.SetResult(new WeatherReading("Eski konum", 10));
        await refresh.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Null(cache.GetCurrent());
        Assert.Equal(0, notifier.Calls);
    }

    private sealed class RecordingScreenNotifier : ISignageScreenNotifier
    {
        public int Calls { get; private set; }

        public Task PublishChangedAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task OpenMeteoProvider_MapsCurrentWeather()
    {
        var handler = new StubHttpMessageHandler(
            (_, _) => Task.FromResult(JsonResponse("""{"current":{"temperature_2m":12.5,"weather_code":2}}""")));
        var provider = new OpenMeteoWeatherProvider(
            new StubHttpClientFactory(handler),
            EnabledOptions());

        var reading = await provider.FetchCurrentAsync(DefaultCoordinates, CancellationToken.None);

        Assert.NotNull(reading);
        Assert.Equal("Parçalı bulutlu", reading!.Description);
        Assert.Equal(13, reading.TemperatureC);
        var requestUri = Assert.Single(handler.RequestUris);
        Assert.Contains("latitude=41.0083", requestUri.AbsoluteUri, StringComparison.Ordinal);
        Assert.Contains("longitude=28.9784", requestUri.AbsoluteUri, StringComparison.Ordinal);
        Assert.Contains("current=temperature_2m,weather_code", requestUri.AbsoluteUri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpenMeteoProvider_UsesInvariantUrlAndHandlesTimeout()
    {
        var previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

            var handler = new StubHttpMessageHandler(
                (_, _) => Task.FromResult(JsonResponse("""{"current":{"temperature_2m":10.5,"weather_code":999}}""")));
            var provider = new OpenMeteoWeatherProvider(
                new StubHttpClientFactory(handler),
                EnabledOptions());

            var reading = await provider.FetchCurrentAsync(DefaultCoordinates, CancellationToken.None);

            Assert.NotNull(reading);
            Assert.Equal("Hava durumu", reading!.Description);
            Assert.Equal(11, reading.TemperatureC);
            var requestUri = Assert.Single(handler.RequestUris);
            Assert.Contains("latitude=41.0083", requestUri.AbsoluteUri, StringComparison.Ordinal);
            Assert.Contains("longitude=28.9784", requestUri.AbsoluteUri, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }

        var timeoutHandler = new StubHttpMessageHandler(
            (_, _) => Task.FromException<HttpResponseMessage>(
                new TaskCanceledException("timeout", new TimeoutException())));
        var timeoutProvider = new OpenMeteoWeatherProvider(
            new StubHttpClientFactory(timeoutHandler),
            EnabledOptions());
        Assert.Null(await timeoutProvider.FetchCurrentAsync(DefaultCoordinates, CancellationToken.None));

        var invalidHandler = new StubHttpMessageHandler(
            (_, _) => Task.FromResult(JsonResponse("""{"current":{"temperature_2m":"hot","weather_code":2}}""")));
        var invalidProvider = new OpenMeteoWeatherProvider(
            new StubHttpClientFactory(invalidHandler),
            EnabledOptions());
        Assert.Null(await invalidProvider.FetchCurrentAsync(DefaultCoordinates, CancellationToken.None));

        var httpErrorHandler = new StubHttpMessageHandler(
            (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));
        var httpErrorProvider = new OpenMeteoWeatherProvider(
            new StubHttpClientFactory(httpErrorHandler),
            EnabledOptions());
        Assert.Null(await httpErrorProvider.FetchCurrentAsync(DefaultCoordinates, CancellationToken.None));

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var callerCancelledHandler = new StubHttpMessageHandler(
            (_, token) => Task.FromCanceled<HttpResponseMessage>(token));
        var callerCancelledProvider = new OpenMeteoWeatherProvider(
            new StubHttpClientFactory(callerCancelledHandler),
            EnabledOptions());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => callerCancelledProvider.FetchCurrentAsync(DefaultCoordinates, cancelled.Token));
    }

    private static HttpResponseMessage JsonResponse(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private sealed class StubHttpClientFactory : IHttpClientFactory
    {
        private readonly HttpClient _client;

        public StubHttpClientFactory(HttpMessageHandler handler) => _client = new HttpClient(handler);

        public HttpClient CreateClient(string name) => _client;
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>> _queue;

        public StubHttpMessageHandler(
            params Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>[] handlers)
        {
            _queue = new Queue<Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>>(handlers);
        }

        public List<Uri> RequestUris { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestUris.Add(request.RequestUri!);
            if (_queue.Count == 0)
            {
                throw new InvalidOperationException("No stub response configured.");
            }

            return _queue.Dequeue()(request, cancellationToken);
        }
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = new();

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, formatter(state, exception)));
        }

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();

            public void Dispose()
            {
            }
        }
    }
}
