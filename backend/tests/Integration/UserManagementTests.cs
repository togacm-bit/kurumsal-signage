using System.Net;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.IntegrationTests.Fixtures;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class UserManagementTests : IdentityTestBase
{
    public UserManagementTests(PostgresFixture postgres) : base(postgres)
    {
    }

    [Fact]
    public async Task OnlyAdminCanManageUsers()
    {
        var admin = await CreateAdminClientAsync();

        foreach (var role in new[] { UserRole.SafetySpecialist, UserRole.Viewer, UserRole.Participant })
        {
            var (client, _) = await CreateActiveUserAsync(admin, $"user-{role}", role);

            using var list = await client.GetAsync("/api/users");
            Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);

            using var create = await CreateUserAsync(admin, $"other-{role}", UserRole.Viewer);
            Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        }
    }

    [Fact]
    public async Task DuplicateUsernameAndInvalidRole_AreRejected()
    {
        var admin = await CreateAdminClientAsync();
        using var created = await CreateUserAsync(admin, "ali", UserRole.Participant);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        using var duplicate = await CreateUserAsync(admin, "ali", UserRole.Participant);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        using var duplicateJson = await ReadJsonAsync(duplicate);
        Assert.Equal(
            "Bu kullanıcı adı zaten kullanılıyor.",
            duplicateJson.RootElement.GetProperty("title").GetString());

        using var invalid = await PostAsync(admin, "/api/users", new
        {
            username = "veli",
            displayName = "Veli",
            role = "SuperUser",
            temporaryPassword = "temporary-pass-123"
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var invalidJson = await ReadJsonAsync(invalid);
        Assert.Equal("Geçersiz rol.", invalidJson.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task DuplicateUsername_DifferentCase_IsRejected()
    {
        var admin = await CreateAdminClientAsync();
        using var created = await CreateUserAsync(admin, "MixedCase", UserRole.Viewer);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        using var duplicate = await CreateUserAsync(admin, "MIXEDCASE", UserRole.Viewer);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
    }

    [Fact]
    public async Task CreatedUsername_IsStoredLowercase()
    {
        var admin = await CreateAdminClientAsync();
        using var created = await CreateUserAsync(admin, "MixedCase", UserRole.Viewer);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        using var json = await ReadJsonAsync(created);
        Assert.Equal("mixedcase", json.RootElement.GetProperty("username").GetString());
    }

    [Fact]
    public async Task CreateUser_WithTemporaryPassword_ForcesChangeOnFirstLogin()
    {
        var admin = await CreateAdminClientAsync();
        using var created = await CreateUserAsync(admin, "first-login", UserRole.Participant);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var client = await CreateClientAndWaitAsync();
        using var login = await SignageApiFactory.LoginAsync(client, "first-login", "temporary-pass-123");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var json = await ReadJsonAsync(login);
        Assert.True(json.RootElement.GetProperty("mustChangePassword").GetBoolean());

        using var users = await client.GetAsync("/api/users");
        Assert.Equal(HttpStatusCode.Forbidden, users.StatusCode);
    }

    [Fact]
    public async Task ResetPassword_ForcesChangeOnNextLogin()
    {
        var admin = await CreateAdminClientAsync();
        var (userClient, _) = await CreateActiveUserAsync(admin, "reset-me", UserRole.Participant);

        var me = await userClient.GetAsync("/api/auth/me");
        using var meJson = await ReadJsonAsync(me);
        var userId = meJson.RootElement.GetProperty("id").GetGuid();

        using var reset = await PostAsync(admin, $"/api/users/{userId}/reset-password", new
        {
            temporaryPassword = "reset-pass-1234"
        });
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

        using var oldSession = await userClient.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, oldSession.StatusCode);

        var fresh = await CreateClientAndWaitAsync();
        using var login = await SignageApiFactory.LoginAsync(fresh, "reset-me", "reset-pass-1234");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var loginJson = await ReadJsonAsync(login);
        Assert.True(loginJson.RootElement.GetProperty("mustChangePassword").GetBoolean());
    }

    [Fact]
    public async Task DeactivatedUser_CannotLoginAndSessionIsRevoked()
    {
        var admin = await CreateAdminClientAsync();
        var (userClient, password) = await CreateActiveUserAsync(admin, "leave-me", UserRole.Viewer);

        var me = await userClient.GetAsync("/api/auth/me");
        using var meJson = await ReadJsonAsync(me);
        var userId = meJson.RootElement.GetProperty("id").GetGuid();

        using var deactivate = await PostWithoutBodyAsync(admin, $"/api/users/{userId}/deactivate");
        Assert.Equal(HttpStatusCode.NoContent, deactivate.StatusCode);

        using var oldSession = await userClient.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, oldSession.StatusCode);

        var fresh = await CreateClientAndWaitAsync();
        using var login = await SignageApiFactory.LoginAsync(fresh, "leave-me", password);
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }
}
