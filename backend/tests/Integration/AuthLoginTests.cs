using System.Net;
using KurumsalSignage.IntegrationTests.Fixtures;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class AuthLoginTests : IdentityTestBase
{
    public AuthLoginTests(PostgresFixture postgres) : base(postgres)
    {
    }

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsRoleHome()
    {
        var client = await CreateClientAndWaitAsync();

        using var response = await SignageApiFactory.LoginAsync(
            client,
            SignageApiFactory.AdminUsername,
            SignageApiFactory.AdminPassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        var user = json.RootElement.GetProperty("user");
        Assert.Equal("admin", user.GetProperty("username").GetString());
        Assert.Equal("Admin", user.GetProperty("role").GetString());
        Assert.True(json.RootElement.GetProperty("mustChangePassword").GetBoolean());

        using var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task Login_WithWrongUsernameOrPassword_ReturnsSameGenericMessage()
    {
        var client = await CreateClientAndWaitAsync();

        using var wrongUsername = await SignageApiFactory.LoginAsync(client, "nobody", "some-password");
        using var wrongPassword = await SignageApiFactory.LoginAsync(client, "admin", "wrong-password");

        Assert.Equal(HttpStatusCode.Unauthorized, wrongUsername.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);

        using var first = await ReadJsonAsync(wrongUsername);
        using var second = await ReadJsonAsync(wrongPassword);
        Assert.Equal("Kullanıcı adı veya parola hatalı.", first.RootElement.GetProperty("title").GetString());
        Assert.Equal(
            first.RootElement.GetProperty("title").GetString(),
            second.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Login_UsernameIsCaseInsensitive()
    {
        var client = await CreateClientAndWaitAsync();

        using var response = await SignageApiFactory.LoginAsync(client, "ADMIN", SignageApiFactory.AdminPassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Login_PasswordIsCaseSensitive()
    {
        var client = await CreateClientAndWaitAsync();

        using var response = await SignageApiFactory.LoginAsync(client, "admin", "ADMIN-PASS-123");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
