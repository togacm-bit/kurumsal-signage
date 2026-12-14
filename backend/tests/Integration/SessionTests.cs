using System.Net;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.IntegrationTests.Fixtures;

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
}
