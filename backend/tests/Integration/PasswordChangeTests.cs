using System.Net;
using KurumsalSignage.IntegrationTests.Fixtures;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class PasswordChangeTests : IdentityTestBase
{
    public PasswordChangeTests(PostgresFixture postgres) : base(postgres)
    {
    }

    [Fact]
    public async Task MustChangePassword_BlocksOtherEndpoints()
    {
        var client = await CreateClientAndWaitAsync();
        using var login = await SignageApiFactory.LoginAsync(
            client,
            SignageApiFactory.AdminUsername,
            SignageApiFactory.AdminPassword);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);

        using var users = await client.GetAsync("/api/users");
        Assert.Equal(HttpStatusCode.Forbidden, users.StatusCode);
    }

    [Fact]
    public async Task ShortNewPassword_IsRejected()
    {
        var client = await CreateClientAndWaitAsync();
        using var login = await SignageApiFactory.LoginAsync(
            client,
            SignageApiFactory.AdminUsername,
            SignageApiFactory.AdminPassword);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var response = await PostAsync(client, "/api/auth/change-password", new
        {
            currentPassword = SignageApiFactory.AdminPassword,
            newPassword = "short"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.Equal("Parola en az 8 karakter olmalıdır.", json.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task WrongCurrentPassword_IsRejected()
    {
        var admin = await CreateAdminClientAsync();

        using var response = await PostAsync(admin, "/api/auth/change-password", new
        {
            currentPassword = "not-the-password",
            newPassword = "another-pass-123"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.Equal("Mevcut parola hatalı.", json.RootElement.GetProperty("title").GetString());
    }
}
