using System.Net;
using System.Text.Json;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.SignalR.Client;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class SessionRevocationHubTests : IdentityTestBase
{
    private const string TrainingHubUrl = "https://localhost/hubs/training";
    private const string QuizHubUrl = "https://localhost/hubs/quiz";
    private const string SignageHubUrl = "https://localhost/hubs/signage";
    private const string ActivePassword = "user-pass-123";
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(10);

    public SessionRevocationHubTests(PostgresFixture postgres) : base(postgres)
    {
    }

    [Fact]
    public async Task Logout_ClosesCurrentSessionHubConnectionsAndBlocksReconnect()
    {
        var admin = await CreateAdminClientAsync();
        var (client, handler, _) = await CreateActiveCookieUserAsync(admin, "logout-user", UserRole.Participant);
        var sessionCookie = SessionCookieValue(handler);
        await using var connection = CreateHubConnection(handler, QuizHubUrl);
        var closed = ClosedSignal(connection);
        await connection.StartAsync();

        using var logout = await PostWithoutBodyAsync(client, "/api/auth/logout");
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        await closed.Task.WaitAsync(CloseTimeout);
        await AssertReconnectRejectedAsync(sessionCookie, QuizHubUrl);
    }

    [Fact]
    public async Task AdminRevokeSession_ClosesOnlyRevokedSessionConnection()
    {
        var admin = await CreateAdminClientAsync();
        var (clientA, handlerA, userId) = await CreateActiveCookieUserAsync(admin, "revoke-user", UserRole.Participant);
        Clock.Advance(TimeSpan.FromSeconds(5));
        var (clientB, handlerB) = await LoginExistingCookieClientAsync("revoke-user");
        var sessionCookieB = SessionCookieValue(handlerB);

        using var sessions = await admin.GetAsync($"/api/users/{userId}/sessions");
        Assert.Equal(HttpStatusCode.OK, sessions.StatusCode);
        using var sessionsJson = await ReadJsonAsync(sessions);
        var ordered = sessionsJson.RootElement.EnumerateArray()
            .OrderBy(session => session.GetProperty("createdAtUtc").GetDateTimeOffset())
            .ToList();
        Assert.Equal(2, ordered.Count);
        var olderSessionId = ordered[0].GetProperty("id").GetGuid();
        var newerSessionId = ordered[1].GetProperty("id").GetGuid();
        Assert.NotEqual(olderSessionId, newerSessionId);

        await using var connectionA = CreateHubConnection(handlerA, TrainingHubUrl);
        await using var connectionB = CreateHubConnection(handlerB, TrainingHubUrl);
        var sessionChanged = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        connectionA.On<JsonElement>("SessionChanged", payload => sessionChanged.TrySetResult(payload));
        var closedB = ClosedSignal(connectionB);
        await connectionA.StartAsync();
        await connectionB.StartAsync();

        using var revoke = await PostWithoutBodyAsync(
            admin,
            $"/api/users/{userId}/sessions/{newerSessionId}/revoke");
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);

        await closedB.Task.WaitAsync(CloseTimeout);
        Assert.Equal(HubConnectionState.Connected, connectionA.State);

        using var started = await PostAsync(admin, "/api/training/sessions", new
        {
            title = "Oturum devam ediyor",
            description = "Kısa bilgilendirme",
            equipmentIds = new[] { "fire-extinguisher" }
        });
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        var delivered = await sessionChanged.Task.WaitAsync(CloseTimeout);
        Assert.Equal(JsonValueKind.Object, delivered.ValueKind);

        await AssertReconnectRejectedAsync(sessionCookieB, TrainingHubUrl);
        Assert.Equal(HttpStatusCode.OK, (await clientA.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task RoleChange_ClosesTrainerConnectionAndBlocksReconnect()
    {
        var admin = await CreateAdminClientAsync();
        var (_, trainerHandler, trainerId) = await CreateActiveCookieUserAsync(
            admin,
            "trainer-role-change",
            UserRole.SafetySpecialist);
        var trainerCookie = SessionCookieValue(trainerHandler);
        await using var trainerConnection = CreateHubConnection(trainerHandler, TrainingHubUrl);
        var firstParticipantsChanged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var participantsChangedCount = 0;
        trainerConnection.On<JsonElement[]>("ParticipantsChanged", _ =>
        {
            Interlocked.Increment(ref participantsChangedCount);
            firstParticipantsChanged.TrySetResult();
        });
        var trainerClosed = ClosedSignal(trainerConnection);
        await trainerConnection.StartAsync();

        using (var started = await StartTrainingAsync(admin))
        {
            Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        }

        var (participantClient, _) = await CreateActiveUserAsync(admin, "role-participant-1", UserRole.Participant);
        using (var join = await PostWithoutBodyAsync(participantClient, "/api/training/participation/join"))
        {
            Assert.Equal(HttpStatusCode.OK, join.StatusCode);
        }

        await firstParticipantsChanged.Task.WaitAsync(CloseTimeout);

        using var roleChange = await PatchAsync(admin, $"/api/users/{trainerId}/role", new { role = "Viewer" });
        Assert.Equal(HttpStatusCode.OK, roleChange.StatusCode);

        await trainerClosed.Task.WaitAsync(CloseTimeout);
        var countAfterRoleChange = Volatile.Read(ref participantsChangedCount);

        var (secondParticipant, _) = await CreateActiveUserAsync(admin, "role-participant-2", UserRole.Participant);
        using (var join = await PostWithoutBodyAsync(secondParticipant, "/api/training/participation/join"))
        {
            Assert.Equal(HttpStatusCode.OK, join.StatusCode);
        }

        await Task.Delay(500);
        Assert.Equal(countAfterRoleChange, Volatile.Read(ref participantsChangedCount));
        await AssertReconnectRejectedAsync(trainerCookie, TrainingHubUrl);
    }

    [Fact]
    public async Task Deactivate_ClosesAllUserConnections()
    {
        var admin = await CreateAdminClientAsync();
        var (_, participantHandler, userId) = await CreateActiveCookieUserAsync(
            admin,
            "deactivate-user",
            UserRole.Participant);
        var participantCookie = SessionCookieValue(participantHandler);
        await using var connection = CreateHubConnection(participantHandler, SignageHubUrl);
        var closed = ClosedSignal(connection);
        await connection.StartAsync();

        using var deactivate = await PostWithoutBodyAsync(admin, $"/api/users/{userId}/deactivate");
        Assert.Equal(HttpStatusCode.NoContent, deactivate.StatusCode);

        await closed.Task.WaitAsync(CloseTimeout);
        await AssertReconnectRejectedAsync(participantCookie, SignageHubUrl);
    }

    [Fact]
    public async Task ResetPassword_ClosesAllUserConnections()
    {
        var admin = await CreateAdminClientAsync();
        var (_, participantHandler, userId) = await CreateActiveCookieUserAsync(
            admin,
            "reset-password-user",
            UserRole.Participant);
        var participantCookie = SessionCookieValue(participantHandler);
        await using var connection = CreateHubConnection(participantHandler, TrainingHubUrl);
        var closed = ClosedSignal(connection);
        await connection.StartAsync();

        using var reset = await PostAsync(admin, $"/api/users/{userId}/reset-password", new
        {
            temporaryPassword = "temporary-pass-456"
        });
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

        await closed.Task.WaitAsync(CloseTimeout);
        await AssertReconnectRejectedAsync(participantCookie, TrainingHubUrl);
    }

    [Fact]
    public async Task StaffRelogin_ClosesPreviousSessionConnection()
    {
        var admin = await CreateAdminClientAsync();
        var (_, firstHandler, _) = await CreateActiveCookieUserAsync(
            admin,
            "staff-relogin",
            UserRole.SafetySpecialist);
        var firstCookie = SessionCookieValue(firstHandler);
        await using var firstConnection = CreateHubConnection(firstHandler, TrainingHubUrl);
        var firstClosed = ClosedSignal(firstConnection);
        await firstConnection.StartAsync();

        var (_, secondHandler) = await LoginExistingCookieClientAsync("staff-relogin");

        await firstClosed.Task.WaitAsync(CloseTimeout);
        await using var secondConnection = CreateHubConnection(secondHandler, TrainingHubUrl);
        await secondConnection.StartAsync();
        Assert.Equal(HubConnectionState.Connected, secondConnection.State);
        await AssertReconnectRejectedAsync(firstCookie, TrainingHubUrl);
    }

    [Fact]
    public async Task ChangePassword_ClosesOtherSessionConnectionsAndKeepsCurrent()
    {
        var admin = await CreateAdminClientAsync();
        var (clientA, handlerA, _) = await CreateActiveCookieUserAsync(admin, "password-user", UserRole.Participant);
        Clock.Advance(TimeSpan.FromSeconds(5));
        var (_, handlerB) = await LoginExistingCookieClientAsync("password-user");
        var sessionCookieB = SessionCookieValue(handlerB);
        await using var connectionA = CreateHubConnection(handlerA, QuizHubUrl);
        await using var connectionB = CreateHubConnection(handlerB, QuizHubUrl);
        var closedB = ClosedSignal(connectionB);
        await connectionA.StartAsync();
        await connectionB.StartAsync();

        using var change = await PostAsync(clientA, "/api/auth/change-password", new
        {
            currentPassword = ActivePassword,
            newPassword = "new-pass-456"
        });
        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);

        await closedB.Task.WaitAsync(CloseTimeout);
        Assert.Equal(HubConnectionState.Connected, connectionA.State);
        using var current = await clientA.GetAsync("/api/training/participation/current");
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
        await AssertReconnectRejectedAsync(sessionCookieB, QuizHubUrl);
        var (revokedClientB, _) = CreateClientWithSessionCookie(sessionCookieB);
        using (revokedClientB)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await revokedClientB.GetAsync("/api/auth/me")).StatusCode);
        }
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

    private async Task<HttpResponseMessage> StartTrainingAsync(HttpClient admin) =>
        await PostAsync(admin, "/api/training/sessions", new
        {
            title = "Rol değişikliği oturumu",
            description = "Kısa bilgilendirme",
            equipmentIds = new[] { "fire-extinguisher" }
        });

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
}
