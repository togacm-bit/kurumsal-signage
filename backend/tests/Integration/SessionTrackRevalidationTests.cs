using System.Collections.Concurrent;
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using KurumsalSignage.Api.Auth;
using KurumsalSignage.Api.Realtime;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Identity.Abstractions;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class SessionTrackRevalidationTests : IdentityTestBase
{
    private const string TrainingHubUrl = "https://localhost/hubs/training";
    private const string QuizHubUrl = "https://localhost/hubs/quiz";
    private const string SignageHubUrl = "https://localhost/hubs/signage";
    private const string ActivePassword = "user-pass-123";
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(10);

    private readonly ConcurrentQueue<GroupAdd> _groupAdds = new();
    private Action<HubCallerContext>? _beforeTrack;

    public SessionTrackRevalidationTests(PostgresFixture postgres) : base(postgres)
    {
    }

    protected override SignageApiFactory CreateFactory() => new(ConnectionString)
    {
        TestServices = services =>
        {
            services.RemoveAll<IHubConnectionRegistry>();
            services.AddSingleton<IHubConnectionRegistry>(provider =>
                new InterceptingHubConnectionRegistry(
                    provider.GetRequiredService<HubConnectionRegistry>(),
                    () => _beforeTrack));

            services.RemoveAll<HubLifetimeManager<TrainingHub>>();
            services.AddSingleton<HubLifetimeManager<TrainingHub>>(provider =>
                new RecordingHubLifetimeManager<TrainingHub>(
                    new DefaultHubLifetimeManager<TrainingHub>(
                        provider.GetRequiredService<ILogger<DefaultHubLifetimeManager<TrainingHub>>>()),
                    _groupAdds));

            services.RemoveAll<HubLifetimeManager<QuizLiveHub>>();
            services.AddSingleton<HubLifetimeManager<QuizLiveHub>>(provider =>
                new RecordingHubLifetimeManager<QuizLiveHub>(
                    new DefaultHubLifetimeManager<QuizLiveHub>(
                        provider.GetRequiredService<ILogger<DefaultHubLifetimeManager<QuizLiveHub>>>()),
                    _groupAdds));
        }
    };

    [Fact]
    public async Task Connect_WhenSessionRevokedBetweenHandshakeAndTrack_ClosesConnectionAndSkipsGroups()
    {
        var admin = await CreateAdminClientAsync();
        var (_, trainerHandler, _) = await CreateActiveCookieUserAsync(
            admin,
            "race-revoke",
            UserRole.SafetySpecialist);
        var trainerCookie = SessionCookieValue(trainerHandler);
        _beforeTrack = context =>
        {
            var sessionId = Guid.Parse(context.User!.FindFirstValue(SessionCookieEvents.SessionIdClaim)!);
            using var scope = Factory.Services.CreateScope();
            var authentication = scope.ServiceProvider.GetRequiredService<AuthenticationService>();
            authentication.LogoutAsync(sessionId, CancellationToken.None).GetAwaiter().GetResult();
        };

        await using var connection = CreateWebSocketHubConnection(trainerHandler, TrainingHubUrl);
        var closed = ClosedSignal(connection);
        await connection.StartAsync();

        await closed.Task.WaitAsync(CloseTimeout);
        Assert.DoesNotContain(_groupAdds, add => add.Hub == typeof(TrainingHub));
        await AssertReconnectRejectedAsync(trainerCookie, TrainingHubUrl);
    }

    [Fact]
    public async Task Connect_WhenRoleChangesBetweenHandshakeAndTrack_ClosesConnection()
    {
        var admin = await CreateAdminClientAsync();
        var (_, trainerHandler, trainerId) = await CreateActiveCookieUserAsync(
            admin,
            "race-role",
            UserRole.SafetySpecialist);
        var trainerCookie = SessionCookieValue(trainerHandler);
        _beforeTrack = _ =>
        {
            using var scope = Factory.Services.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
            var user = users.FindByIdAsync(trainerId, CancellationToken.None).GetAwaiter().GetResult();
            Assert.NotNull(user);
            user.ChangeRole(UserRole.Viewer);
            users.SaveChangesAsync(CancellationToken.None).GetAwaiter().GetResult();
        };

        await using var connection = CreateWebSocketHubConnection(trainerHandler, QuizHubUrl);
        var closed = ClosedSignal(connection);
        await connection.StartAsync();

        await closed.Task.WaitAsync(CloseTimeout);
        Assert.DoesNotContain(_groupAdds, add => add.Hub == typeof(QuizLiveHub));
        await AssertReconnectRejectedAsync(trainerCookie, QuizHubUrl);
    }

    [Fact]
    public async Task Connect_WhenUserDeactivatedBetweenHandshakeAndTrack_ClosesConnection()
    {
        var admin = await CreateAdminClientAsync();
        var (_, participantHandler, participantId) = await CreateActiveCookieUserAsync(
            admin,
            "race-deactivate",
            UserRole.Participant);
        var participantCookie = SessionCookieValue(participantHandler);
        _beforeTrack = _ =>
        {
            using var scope = Factory.Services.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
            var user = users.FindByIdAsync(participantId, CancellationToken.None).GetAwaiter().GetResult();
            Assert.NotNull(user);
            user.Deactivate();
            users.SaveChangesAsync(CancellationToken.None).GetAwaiter().GetResult();
        };

        await using var connection = CreateWebSocketHubConnection(participantHandler, SignageHubUrl);
        var closed = ClosedSignal(connection);
        await connection.StartAsync();

        await closed.Task.WaitAsync(CloseTimeout);
        await AssertReconnectRejectedAsync(participantCookie, SignageHubUrl);
    }

    [Fact]
    public async Task Connect_WhenSessionExpiresBetweenHandshakeAndTrack_ClosesConnection()
    {
        var admin = await CreateAdminClientAsync();
        var (_, participantHandler, _) = await CreateActiveCookieUserAsync(
            admin,
            "race-expired",
            UserRole.Participant);
        _beforeTrack = _ => Clock.Advance(TimeSpan.FromDays(2));

        await using var connection = CreateWebSocketHubConnection(participantHandler, TrainingHubUrl);
        var closed = ClosedSignal(connection);
        await connection.StartAsync();

        await closed.Task.WaitAsync(CloseTimeout);
    }

    [Fact]
    public async Task Connect_WhenSessionStaysValid_ReceivesHubEvents()
    {
        _beforeTrack = null;
        var admin = await CreateAdminClientAsync();
        var (_, trainerHandler, _) = await CreateActiveCookieUserAsync(
            admin,
            "valid-trainer",
            UserRole.SafetySpecialist);
        await using var connection = CreateWebSocketHubConnection(trainerHandler, TrainingHubUrl);
        var sessionChanged = new TaskCompletionSource<JsonElement>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<JsonElement>("SessionChanged", payload => sessionChanged.TrySetResult(payload));
        await connection.StartAsync();

        Assert.Equal(HubConnectionState.Connected, connection.State);
        await WaitForAsync(
            () => _groupAdds.Any(add =>
                add.Hub == typeof(TrainingHub) && add.GroupName == TrainingHub.TrainerGroup),
            CloseTimeout);

        using var started = await PostAsync(admin, "/api/training/sessions", new
        {
            title = "Geçerli oturum",
            description = "Kısa bilgilendirme",
            equipmentIds = new[] { "fire-extinguisher" }
        });
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        var delivered = await sessionChanged.Task.WaitAsync(CloseTimeout);
        Assert.Equal(JsonValueKind.Object, delivered.ValueKind);
    }

    private HubConnection CreateWebSocketHubConnection(CookieContainerHandler handler, string hubUrl)
    {
        var cookie = handler.Container.GetCookies(new Uri("https://localhost"))["ks.session"];
        Assert.NotNull(cookie);
        var server = Factory.Server;
        return new HubConnectionBuilder()
            .WithUrl(hubUrl, options =>
            {
                options.Transports = HttpTransportType.WebSockets;
                options.SkipNegotiation = true;
                options.WebSocketFactory = async (context, cancellationToken) =>
                {
                    var wsClient = server.CreateWebSocketClient();
                    wsClient.ConfigureRequest = request =>
                        request.Headers["Cookie"] = $"ks.session={cookie.Value}";
                    return await wsClient.ConnectAsync(context.Uri, cancellationToken);
                };
            })
            .Build();
    }

    private static HubConnection CreateHubConnection(CookieContainerHandler handler, string hubUrl) =>
        new HubConnectionBuilder()
            .WithUrl(hubUrl, options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => handler;
            })
            .Build();

    private static TaskCompletionSource<Exception?> ClosedSignal(HubConnection connection)
    {
        var closed = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.Closed += exception =>
        {
            closed.TrySetResult(exception);
            return Task.CompletedTask;
        };
        return closed;
    }

    private static async Task WaitForAsync(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(50);
        }

        Assert.Fail("Beklenen koşul zaman aşımına uğradı.");
    }

    private Task<(HttpClient Client, CookieContainerHandler Handler)> CreateCookieClientAsync()
    {
        var handler = new CookieContainerHandler();
        var client = Factory.CreateDefaultClient(new Uri("https://localhost"), handler);
        return Task.FromResult((client, handler));
    }

    private async Task<(HttpClient Client, CookieContainerHandler Handler)> LoginExistingCookieClientAsync(
        string username)
    {
        var (client, handler) = await CreateCookieClientAsync();
        using var login = await SignageApiFactory.LoginAsync(client, username, ActivePassword);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return (client, handler);
    }

    private async Task<(HttpClient Client, CookieContainerHandler Handler, Guid UserId)> CreateActiveCookieUserAsync(
        HttpClient admin,
        string username,
        UserRole role)
    {
        using var created = await CreateUserAsync(admin, username, role);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var (client, handler) = await CreateCookieClientAsync();
        using var login = await SignageApiFactory.LoginAsync(client, username, "temporary-pass-123");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var change = await PostAsync(client, "/api/auth/change-password", new
        {
            currentPassword = "temporary-pass-123",
            newPassword = ActivePassword
        });
        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);

        using var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        using var meJson = await ReadJsonAsync(me);
        var userId = meJson.RootElement.GetProperty("id").GetGuid();
        return (client, handler, userId);
    }

    private static string SessionCookieValue(CookieContainerHandler handler)
    {
        var cookie = handler.Container.GetCookies(new Uri("https://localhost"))["ks.session"];
        Assert.NotNull(cookie);
        return cookie.Value;
    }

    private (HttpClient Client, CookieContainerHandler Handler) CreateClientWithSessionCookie(
        string sessionCookieValue)
    {
        var handler = new CookieContainerHandler();
        handler.Container.Add(
            new Uri("https://localhost"),
            new Cookie("ks.session", sessionCookieValue) { Path = "/", Secure = true });
        var client = Factory.CreateDefaultClient(new Uri("https://localhost"), handler);
        return (client, handler);
    }

    private async Task AssertReconnectRejectedAsync(string sessionCookieValue, string hubUrl)
    {
        var (revokedClient, revokedHandler) = CreateClientWithSessionCookie(sessionCookieValue);
        using (revokedClient)
        {
            await using var connection = CreateHubConnection(revokedHandler, hubUrl);
            var exception = await Assert.ThrowsAnyAsync<Exception>(() => connection.StartAsync());
            Assert.True(IsUnauthorized(exception), $"Hub yeniden bağlanması 401 ile reddedilmeliydi: {exception}");
        }
    }

    private static bool IsUnauthorized(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized })
            {
                return true;
            }
        }

        return exception.ToString().Contains("401", StringComparison.Ordinal);
    }

    private sealed record GroupAdd(Type Hub, string ConnectionId, string GroupName);

    private sealed class InterceptingHubConnectionRegistry(
        IHubConnectionRegistry inner,
        Func<Action<HubCallerContext>?> beforeTrackAccessor) : IHubConnectionRegistry
    {
        public void Track(HubCallerContext context)
        {
            beforeTrackAccessor()?.Invoke(context);
            inner.Track(context);
        }

        public void Untrack(string connectionId) => inner.Untrack(connectionId);
    }

    private sealed class RecordingHubLifetimeManager<THub>(
        HubLifetimeManager<THub> inner,
        ConcurrentQueue<GroupAdd> adds) : HubLifetimeManager<THub>
        where THub : Hub
    {
        public override Task OnConnectedAsync(HubConnectionContext connection) =>
            inner.OnConnectedAsync(connection);

        public override Task OnDisconnectedAsync(HubConnectionContext connection) =>
            inner.OnDisconnectedAsync(connection);

        public override Task SendAllAsync(
            string methodName,
            object?[] args,
            CancellationToken cancellationToken = default) =>
            inner.SendAllAsync(methodName, args, cancellationToken);

        public override Task SendAllExceptAsync(
            string methodName,
            object?[] args,
            IReadOnlyList<string> excludedConnectionIds,
            CancellationToken cancellationToken = default) =>
            inner.SendAllExceptAsync(methodName, args, excludedConnectionIds, cancellationToken);

        public override Task SendConnectionAsync(
            string connectionId,
            string methodName,
            object?[] args,
            CancellationToken cancellationToken = default) =>
            inner.SendConnectionAsync(connectionId, methodName, args, cancellationToken);

        public override Task SendConnectionsAsync(
            IReadOnlyList<string> connectionIds,
            string methodName,
            object?[] args,
            CancellationToken cancellationToken = default) =>
            inner.SendConnectionsAsync(connectionIds, methodName, args, cancellationToken);

        public override Task SendGroupAsync(
            string groupName,
            string methodName,
            object?[] args,
            CancellationToken cancellationToken = default) =>
            inner.SendGroupAsync(groupName, methodName, args, cancellationToken);

        public override Task SendGroupsAsync(
            IReadOnlyList<string> groupNames,
            string methodName,
            object?[] args,
            CancellationToken cancellationToken = default) =>
            inner.SendGroupsAsync(groupNames, methodName, args, cancellationToken);

        public override Task SendGroupExceptAsync(
            string groupName,
            string methodName,
            object?[] args,
            IReadOnlyList<string> excludedConnectionIds,
            CancellationToken cancellationToken = default) =>
            inner.SendGroupExceptAsync(
                groupName,
                methodName,
                args,
                excludedConnectionIds,
                cancellationToken);

        public override Task SendUserAsync(
            string userId,
            string methodName,
            object?[] args,
            CancellationToken cancellationToken = default) =>
            inner.SendUserAsync(userId, methodName, args, cancellationToken);

        public override Task SendUsersAsync(
            IReadOnlyList<string> userIds,
            string methodName,
            object?[] args,
            CancellationToken cancellationToken = default) =>
            inner.SendUsersAsync(userIds, methodName, args, cancellationToken);

        public override Task AddToGroupAsync(
            string connectionId,
            string groupName,
            CancellationToken cancellationToken = default)
        {
            adds.Enqueue(new GroupAdd(typeof(THub), connectionId, groupName));
            return inner.AddToGroupAsync(connectionId, groupName, cancellationToken);
        }

        public override Task RemoveFromGroupAsync(
            string connectionId,
            string groupName,
            CancellationToken cancellationToken = default) =>
            inner.RemoveFromGroupAsync(connectionId, groupName, cancellationToken);
    }
}
