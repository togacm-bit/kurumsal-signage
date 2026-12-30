using System.Net;
using System.Text.Json;
using KurumsalSignage.Infrastructure.Media;
using Microsoft.Extensions.Logging;

namespace KurumsalSignage.UnitTests.Media;

public sealed class LiveKitAdminClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);

    private static LiveKitMediaOptions Options(bool available = true) => new()
    {
        Url = "wss://livekit.factory.test:7880",
        ApiKey = "devkey",
        ApiSecret = "secret",
        TokenTtlSeconds = 120,
        IsAvailable = available
    };

    [Fact]
    public async Task AdminClient_CallsTwirpWithAdminJwt_AndHandlesFailures()
    {
        var captured = new List<(Uri Uri, string Method, string? Authorization, string Body)>();
        var statuses = new Queue<HttpStatusCode>([
            HttpStatusCode.OK,
            HttpStatusCode.NotFound,
            HttpStatusCode.InternalServerError,
            HttpStatusCode.OK
        ]);
        var state = new MutableClock(Now);
        var options = Options();
        var signer = new LiveKitTokenSigner(options);
        using var http = new HttpClient(new StubHandler(captured, statuses));
        var client = new LiveKitAdminClient(http, options, signer, state);

        var updated = await client.UpdateParticipantAsync(
            "training-s1-floor-u1-g1",
            "user-u1",
            true,
            false,
            ["microphone"],
            CancellationToken.None);
        Assert.True(updated);
        Assert.Single(captured);
        Assert.Equal("https", captured[0].Uri.Scheme);
        Assert.Equal("/twirp/livekit.RoomService/UpdateParticipant", captured[0].Uri.AbsolutePath);
        Assert.Equal("Bearer", captured[0].Method);
        Assert.StartsWith("Bearer ", captured[0].Authorization);
        Assert.Equal(3, captured[0].Authorization!.Split('.').Length);
        using (var body = JsonDocument.Parse(captured[0].Body))
        {
            Assert.Equal("training-s1-floor-u1-g1", body.RootElement.GetProperty("room").GetString());
            Assert.Equal("user-u1", body.RootElement.GetProperty("identity").GetString());
            var permission = body.RootElement.GetProperty("permission");
            Assert.True(permission.GetProperty("canPublish").GetBoolean());
            Assert.False(permission.GetProperty("canSubscribe").GetBoolean());
            Assert.False(permission.GetProperty("canPublishData").GetBoolean());
            Assert.Equal("microphone", permission.GetProperty("canPublishSources")[0].GetString());
        }

        Assert.True(await client.RemoveParticipantAsync("room", "user", CancellationToken.None));
        Assert.False(await client.DeleteRoomAsync("room", CancellationToken.None));
        Assert.True(await client.DeleteRoomAsync("room", CancellationToken.None));

        var disabled = new LiveKitAdminClient(http, Options(available: false), signer, state);
        Assert.False(await disabled.DeleteRoomAsync("room", CancellationToken.None));
        Assert.Equal(4, captured.Count);
    }

    [Fact]
    public async Task AdminClient_LogsClientErrorsAtDebugAndServerErrorsAtWarning()
    {
        var options = Options();
        var signer = new LiveKitTokenSigner(options);
        var clock = new MutableClock(Now);
        var logger = new CapturingLogger<LiveKitAdminClient>();
        using var http = new HttpClient(new StubHandler(
            [],
            new Queue<HttpStatusCode>([HttpStatusCode.BadRequest, HttpStatusCode.InternalServerError])));
        var client = new LiveKitAdminClient(http, options, signer, clock, logger);

        Assert.False(await client.DeleteRoomAsync("room", CancellationToken.None));
        Assert.False(await client.DeleteRoomAsync("room", CancellationToken.None));

        Assert.Equal(2, logger.Entries.Count);
        Assert.Equal(LogLevel.Debug, logger.Entries[0].Level);
        Assert.Contains("400", logger.Entries[0].Message);
        Assert.Equal(LogLevel.Warning, logger.Entries[1].Level);
        Assert.Contains("500", logger.Entries[1].Message);
    }

    [Fact]
    public async Task AdminClient_LogsTimeoutTransportAndUnexpectedFailuresAtWarning()
    {
        var options = Options();
        var signer = new LiveKitTokenSigner(options);
        var clock = new MutableClock(Now);
        var logger = new CapturingLogger<LiveKitAdminClient>();
        var failures = new Queue<Exception>([
            new TaskCanceledException("timeout"),
            new HttpRequestException("offline"),
            new InvalidOperationException("unexpected")
        ]);
        using var http = new HttpClient(new ThrowingHandler(failures));
        var client = new LiveKitAdminClient(http, options, signer, clock, logger);

        Assert.False(await client.DeleteRoomAsync("room", CancellationToken.None));
        Assert.False(await client.DeleteRoomAsync("room", CancellationToken.None));
        Assert.False(await client.DeleteRoomAsync("room", CancellationToken.None));

        Assert.Equal(3, logger.Entries.Count);
        Assert.All(logger.Entries, entry => Assert.Equal(LogLevel.Warning, entry.Level));
        Assert.Contains("zaman aşımına", logger.Entries[0].Message);
        Assert.Contains("ulaşılamadı", logger.Entries[1].Message);
        Assert.Contains("beklenmeyen", logger.Entries[2].Message);
    }

    private sealed class ThrowingHandler(Queue<Exception> failures) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            failures.TryDequeue(out var failure);
            throw failure ?? new InvalidOperationException("empty queue");
        }
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }

    private sealed class StubHandler(
        List<(Uri Uri, string Method, string? Authorization, string Body)> captured,
        Queue<HttpStatusCode> statuses) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            var method = request.Headers.Authorization is null ? string.Empty : request.Headers.Authorization.Scheme;
            var authorization = request.Headers.Authorization is null ? null : $"{request.Headers.Authorization.Scheme} {request.Headers.Authorization.Parameter}";
            captured.Add((request.RequestUri!, method, authorization, body));
            var status = statuses.Count > 0 ? statuses.Dequeue() : HttpStatusCode.OK;
            return new HttpResponseMessage(status);
        }
    }

    private sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
