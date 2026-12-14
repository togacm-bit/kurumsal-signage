using System.Net;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.IntegrationTests.Fixtures;
using Npgsql;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class PasswordStorageTests : IdentityTestBase
{
    public PasswordStorageTests(PostgresFixture postgres) : base(postgres)
    {
    }

    [Fact]
    public async Task PasswordIsStoredOnlyAsHash()
    {
        var admin = await CreateAdminClientAsync();
        using var created = await CreateUserAsync(
            admin,
            "hash-check",
            UserRole.Participant,
            temporaryPassword: "temporary-pass-123");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT password_hash FROM users WHERE username = 'hash-check'",
            connection);
        var hash = (string)(await command.ExecuteScalarAsync())!;

        Assert.NotEqual("temporary-pass-123", hash);
        Assert.DoesNotContain("temporary-pass-123", hash, StringComparison.Ordinal);
        Assert.True(hash.Length > 40);
    }

    [Fact]
    public async Task LoginCreateResetResponsesContainNoPlaintextPassword()
    {
        var client = await CreateClientAndWaitAsync();
        using var login = await SignageApiFactory.LoginAsync(
            client,
            SignageApiFactory.AdminUsername,
            SignageApiFactory.AdminPassword);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var loginBody = await login.Content.ReadAsStringAsync();
        Assert.DoesNotContain(SignageApiFactory.AdminPassword, loginBody, StringComparison.Ordinal);

        using var change = await PostAsync(client, "/api/auth/change-password", new
        {
            currentPassword = SignageApiFactory.AdminPassword,
            newPassword = "admin-new-pass-123"
        });
        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);

        using var created = await CreateUserAsync(
            client,
            "no-plaintext",
            UserRole.Viewer,
            temporaryPassword: "temporary-pass-123");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var createBody = await created.Content.ReadAsStringAsync();
        Assert.DoesNotContain("temporary-pass-123", createBody, StringComparison.Ordinal);

        using var json = await ReadJsonAsync(created);
        var userId = json.RootElement.GetProperty("id").GetGuid();

        using var reset = await PostAsync(client, $"/api/users/{userId}/reset-password", new
        {
            temporaryPassword = "reset-pass-1234"
        });
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        var resetBody = await reset.Content.ReadAsStringAsync();
        Assert.DoesNotContain("reset-pass-1234", resetBody, StringComparison.Ordinal);
    }
}
