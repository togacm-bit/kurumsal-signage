using System.Net;
using KurumsalSignage.IntegrationTests.Fixtures;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class FirstAdminTests : IdentityTestBase
{
    public FirstAdminTests(PostgresFixture postgres) : base(postgres)
    {
    }

    [Fact]
    public async Task BootstrapAdmin_IsCreatedWithForcedPasswordChange()
    {
        var client = await CreateClientAndWaitAsync();

        using var login = await SignageApiFactory.LoginAsync(
            client,
            SignageApiFactory.AdminUsername,
            SignageApiFactory.AdminPassword);

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var loginJson = await ReadJsonAsync(login);
        Assert.True(loginJson.RootElement.GetProperty("mustChangePassword").GetBoolean());

        using var users = await client.GetAsync("/api/users");
        Assert.Equal(HttpStatusCode.Forbidden, users.StatusCode);
        using var usersJson = await ReadJsonAsync(users);
        Assert.Equal(
            "password_change_required",
            usersJson.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task MissingBootstrapConfig_PreventsStartup()
    {
        Factory.Dispose();
        Factory = new SignageApiFactory(ConnectionString) { OmitBootstrapAdmin = true };

        var exception = Assert.ThrowsAny<Exception>(() => Factory.CreateApiClient());
        var messages = Flatten(exception);
        Assert.Contains("BootstrapAdmin", messages, StringComparison.Ordinal);
        Assert.Contains("yapılandırması", messages, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidBootstrapConfig_PreventsStartup()
    {
        Factory.Dispose();
        Factory = new SignageApiFactory(ConnectionString) { InvalidBootstrapPassword = "short" };

        var exception = Assert.ThrowsAny<Exception>(() => Factory.CreateApiClient());
        var messages = Flatten(exception);
        Assert.Contains("BootstrapAdmin", messages, StringComparison.Ordinal);
        Assert.Contains("yapılandırması", messages, StringComparison.Ordinal);
    }

    private static string Flatten(Exception exception)
    {
        var messages = new List<string>();
        for (var current = exception; current is not null; current = current.InnerException)
        {
            messages.Add(current.Message);
        }

        return string.Join(" | ", messages);
    }
}
