using System.Net;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.IntegrationTests.Fixtures;
using Npgsql;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class SessionTests : IdentityTestBase
{
    public SessionTests(PostgresFixture postgres) : base(postgres)
    {
    }

    [Fact]
    public async Task StaffSession_ExpiresAfter8Hours()
    {
        var admin = await CreateAdminClientAsync();

        Clock.Advance(TimeSpan.FromHours(9));

        using var me = await admin.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [Fact]
    public async Task ViewerSession_DoesNotExpireWithTime()
    {
        var admin = await CreateAdminClientAsync();
        var (viewer, _) = await CreateActiveUserAsync(admin, "viewer-device", UserRole.Viewer);

        Clock.Advance(TimeSpan.FromDays(365));

        using var me = await viewer.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task ViewerSession_IsRevokedByAdmin()
    {
        var admin = await CreateAdminClientAsync();
        var (viewer, _) = await CreateActiveUserAsync(admin, "revoke-me", UserRole.Viewer);

        using var me = await viewer.GetAsync("/api/auth/me");
        using var meJson = await ReadJsonAsync(me);
        var userId = meJson.RootElement.GetProperty("id").GetGuid();

        using var sessions = await admin.GetAsync($"/api/users/{userId}/sessions");
        Assert.Equal(HttpStatusCode.OK, sessions.StatusCode);
        using var sessionsJson = await ReadJsonAsync(sessions);
        var sessionId = sessionsJson.RootElement[0].GetProperty("id").GetGuid();

        using var revoke = await PostWithoutBodyAsync(
            admin,
            $"/api/users/{userId}/sessions/{sessionId}/revoke");
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);

        using var after = await viewer.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [Fact]
    public async Task ViewerAndParticipant_AllowConcurrentSessions()
    {
        var admin = await CreateAdminClientAsync();
        var (viewerOne, viewerPassword) = await CreateActiveUserAsync(admin, "viewer-a", UserRole.Viewer);
        var (participantOne, participantPassword) = await CreateActiveUserAsync(admin, "participant-a", UserRole.Participant);

        var viewerTwo = await CreateClientAndWaitAsync();
        var participantTwo = await CreateClientAndWaitAsync();

        using var viewerLogin = await SignageApiFactory.LoginAsync(viewerTwo, "viewer-a", viewerPassword);
        Assert.Equal(HttpStatusCode.OK, viewerLogin.StatusCode);
        using var participantLogin = await SignageApiFactory.LoginAsync(participantTwo, "participant-a", participantPassword);
        Assert.Equal(HttpStatusCode.OK, participantLogin.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await viewerOne.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewerTwo.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await participantOne.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await participantTwo.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task ParticipantSession_ExpiresAfter8Hours()
    {
        var admin = await CreateAdminClientAsync();
        var (participant, _) = await CreateActiveUserAsync(admin, "participant-b", UserRole.Participant);

        Clock.Advance(TimeSpan.FromHours(9));

        using var me = await participant.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [Fact]
    public async Task Logout_InvalidatesSession()
    {
        var admin = await CreateAdminClientAsync();

        using var logout = await PostWithoutBodyAsync(admin, "/api/auth/logout");
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        using var me = await admin.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [Fact]
    public async Task Logout_RevokesTheSessionOnTheServer()
    {
        var admin = await CreateAdminClientAsync();
        var sessionId = await ActiveSessionIdAsync("admin");

        using var logout = await PostWithoutBodyAsync(admin, "/api/auth/logout");
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT revoked_at_utc FROM user_sessions WHERE id = @id",
            connection);
        command.Parameters.AddWithValue("id", sessionId);

        var revokedAt = await command.ExecuteScalarAsync();
        Assert.NotNull(revokedAt);
        Assert.IsNotType<DBNull>(revokedAt);
    }

    [Fact]
    public async Task ExpiredSession_ReturnsSessionExpiredCode()
    {
        var admin = await CreateAdminClientAsync();

        Clock.Advance(TimeSpan.FromHours(9));

        using var me = await admin.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);

        using var json = await ReadJsonAsync(me);
        Assert.Equal(
            "session_expired",
            json.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task ConcurrentStaffLogins_LeaveExactlyOneActiveSession()
    {
        var first = await CreateClientAndWaitAsync();
        var second = await CreateClientAndWaitAsync();
        var firstToken = await SignageApiFactory.GetAntiforgeryTokenAsync(first);
        var secondToken = await SignageApiFactory.GetAntiforgeryTokenAsync(second);

        var results = await Task.WhenAll(
            SignageApiFactory.SendJsonAsync(
                first,
                HttpMethod.Post,
                "/api/auth/login",
                new { username = SignageApiFactory.AdminUsername, password = SignageApiFactory.AdminPassword },
                firstToken),
            SignageApiFactory.SendJsonAsync(
                second,
                HttpMethod.Post,
                "/api/auth/login",
                new { username = SignageApiFactory.AdminUsername, password = SignageApiFactory.AdminPassword },
                secondToken));

        foreach (var result in results)
        {
            Assert.Equal(HttpStatusCode.OK, result.StatusCode);
            result.Dispose();
        }

        // The race is only proven here: count the server-side sessions directly, right after the
        // concurrent logins and before change-password revokes anything.
        await using (var connection = new NpgsqlConnection(ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(
                """
                SELECT count(*) FROM user_sessions
                WHERE revoked_at_utc IS NULL
                  AND user_id = (SELECT id FROM users WHERE username = @username)
                """,
                connection);
            command.Parameters.AddWithValue("username", SignageApiFactory.AdminUsername);
            Assert.Equal(1L, (long)(await command.ExecuteScalarAsync())!);
        }

        using var firstCheck = await first.GetAsync("/api/auth/me");
        var active = firstCheck.StatusCode == HttpStatusCode.OK ? first : second;

        // The first login must change the bootstrap password before browsing admin endpoints.
        using var change = await PostAsync(active, "/api/auth/change-password", new
        {
            currentPassword = SignageApiFactory.AdminPassword,
            newPassword = "admin-new-pass-123"
        });
        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);

        using var me = await active.GetAsync("/api/auth/me");
        using var meJson = await ReadJsonAsync(me);
        var userId = meJson.RootElement.GetProperty("id").GetGuid();

        using var sessions = await active.GetAsync($"/api/users/{userId}/sessions");
        Assert.Equal(HttpStatusCode.OK, sessions.StatusCode);
        using var sessionsJson = await ReadJsonAsync(sessions);
        var activeCount = sessionsJson.RootElement
            .EnumerateArray()
            .Count(session => session.GetProperty("isActive").GetBoolean());
        Assert.Equal(1, activeCount);
    }

    [Fact]
    public async Task NewStaffLogin_ClosesPreviousSession()
    {
        var first = await CreateAdminClientAsync();
        var second = await CreateClientAndWaitAsync();

        using var login = await SignageApiFactory.LoginAsync(second, "admin", "admin-new-pass-123");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var firstMe = await first.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, firstMe.StatusCode);

        using var secondMe = await second.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, secondMe.StatusCode);
    }

    private async Task<Guid> ActiveSessionIdAsync(string username)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT id FROM user_sessions
            WHERE revoked_at_utc IS NULL
              AND user_id = (SELECT id FROM users WHERE username = @username)
            ORDER BY created_at_utc DESC
            LIMIT 1
            """,
            connection);
        command.Parameters.AddWithValue("username", username);
        return (Guid)(await command.ExecuteScalarAsync())!;
    }
}
