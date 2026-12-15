using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KurumsalSignage.Domain.Identity;

namespace KurumsalSignage.IntegrationTests.Fixtures;

public abstract class IdentityTestBase : IAsyncLifetime
{
    protected IdentityTestBase(PostgresFixture postgres) => Postgres = postgres;

    protected PostgresFixture Postgres { get; }

    protected string ConnectionString { get; private set; } = string.Empty;

    protected SignageApiFactory Factory { get; set; } = null!;

    protected MutableTimeProvider Clock => Factory.Clock;

    public virtual async Task InitializeAsync()
    {
        ConnectionString = await Postgres.CreateDatabaseAsync();
        Factory = CreateFactory();
    }

    public virtual async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        await Postgres.DropDatabaseAsync(ConnectionString);
    }

    protected virtual SignageApiFactory CreateFactory() => new(ConnectionString);

    protected async Task<HttpClient> CreateClientAndWaitAsync()
    {
        var client = Factory.CreateApiClient();
        await Factory.WaitForIdentityReadyAsync();
        return client;
    }

    protected async Task<HttpClient> CreateAdminClientAsync()
    {
        var client = await CreateClientAndWaitAsync();
        using var login = await SignageApiFactory.LoginAsync(
            client,
            SignageApiFactory.AdminUsername,
            SignageApiFactory.AdminPassword);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var change = await PostAsync(client, "/api/auth/change-password", new
        {
            currentPassword = SignageApiFactory.AdminPassword,
            newPassword = "admin-new-pass-123"
        });
        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);

        return client;
    }

    protected async Task<HttpResponseMessage> PostAsync(HttpClient client, string url, object body)
    {
        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(client);
        return await SignageApiFactory.SendJsonAsync(client, HttpMethod.Post, url, body, token);
    }

    protected async Task<HttpResponseMessage> PatchAsync(HttpClient client, string url, object body)
    {
        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(client);
        return await SignageApiFactory.SendJsonAsync(client, HttpMethod.Patch, url, body, token);
    }

    protected async Task<HttpResponseMessage> PutAsync(HttpClient client, string url, object body)
    {
        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(client);
        return await SignageApiFactory.SendJsonAsync(client, HttpMethod.Put, url, body, token);
    }

    protected async Task<HttpResponseMessage> PostWithoutBodyAsync(HttpClient client, string url)
    {
        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(client);
        return await SignageApiFactory.SendJsonAsync(client, HttpMethod.Post, url, body: null, token);
    }

    protected async Task<HttpResponseMessage> CreateUserAsync(
        HttpClient adminClient,
        string username,
        UserRole role,
        string temporaryPassword = "temporary-pass-123",
        string displayName = "Test Kullanıcı")
    {
        return await PostAsync(adminClient, "/api/users", new
        {
            username,
            displayName,
            role = role.ToString(),
            temporaryPassword
        });
    }

    protected async Task<(HttpClient Client, string Password)> CreateActiveUserAsync(
        HttpClient adminClient,
        string username,
        UserRole role)
    {
        using var created = await CreateUserAsync(adminClient, username, role);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var client = await CreateClientAndWaitAsync();
        using var login = await SignageApiFactory.LoginAsync(client, username, "temporary-pass-123");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var change = await PostAsync(client, "/api/auth/change-password", new
        {
            currentPassword = "temporary-pass-123",
            newPassword = "user-pass-123"
        });
        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);

        return (client, "user-pass-123");
    }

    protected static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());
}
