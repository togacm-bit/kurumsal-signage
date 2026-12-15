using System.Net;
using KurumsalSignage.IntegrationTests.Fixtures;
using Npgsql;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class LockoutTests : IdentityTestBase
{
    public LockoutTests(PostgresFixture postgres) : base(postgres)
    {
    }

    [Fact]
    public async Task FiveFailedLogins_LockFor15Minutes()
    {
        var client = await CreateClientAndWaitAsync();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var failed = await SignageApiFactory.LoginAsync(
                client,
                SignageApiFactory.AdminUsername,
                "wrong-password");
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        using var locked = await SignageApiFactory.LoginAsync(
            client,
            SignageApiFactory.AdminUsername,
            SignageApiFactory.AdminPassword);
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
    }

    [Fact]
    public async Task FiveConcurrentFailedLogins_StillLockTheAccount()
    {
        var client = await CreateClientAndWaitAsync();
        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(client);

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            SignageApiFactory.SendJsonAsync(
                client,
                HttpMethod.Post,
                "/api/auth/login",
                new { username = SignageApiFactory.AdminUsername, password = "wrong-password" },
                token)));

        try
        {
            foreach (var response in responses)
            {
                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            }
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }

        using var locked = await SignageApiFactory.LoginAsync(
            client,
            SignageApiFactory.AdminUsername,
            SignageApiFactory.AdminPassword);
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
    }

    [Fact]
    public async Task LockedAccount_WithCorrectPassword_ReturnsSameGenericMessage()
    {
        var client = await CreateClientAndWaitAsync();

        using var wrong = await SignageApiFactory.LoginAsync(client, "admin", "wrong-password");
        for (var attempt = 0; attempt < 4; attempt++)
        {
            using var failed = await SignageApiFactory.LoginAsync(client, "admin", "wrong-password");
        }

        using var locked = await SignageApiFactory.LoginAsync(
            client,
            SignageApiFactory.AdminUsername,
            SignageApiFactory.AdminPassword);

        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);
        using var wrongJson = await ReadJsonAsync(wrong);
        using var lockedJson = await ReadJsonAsync(locked);
        Assert.Equal(
            wrongJson.RootElement.GetProperty("title").GetString(),
            lockedJson.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task FailedLoginAfterLockoutExpiry_CountsTheAttemptAsOne()
    {
        var client = await CreateClientAndWaitAsync();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var failed = await SignageApiFactory.LoginAsync(client, "admin", "wrong-password");
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        Clock.Advance(TimeSpan.FromMinutes(16));

        using var afterExpiry = await SignageApiFactory.LoginAsync(client, "admin", "wrong-password");
        Assert.Equal(HttpStatusCode.Unauthorized, afterExpiry.StatusCode);

        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT access_failed_count FROM users WHERE username = @username",
            connection);
        command.Parameters.AddWithValue("username", SignageApiFactory.AdminUsername);
        Assert.Equal(1, (int)(await command.ExecuteScalarAsync())!);
    }

    [Fact]
    public async Task AfterLockoutExpiry_LoginSucceedsAndCounterResets()
    {
        var client = await CreateClientAndWaitAsync();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var failed = await SignageApiFactory.LoginAsync(client, "admin", "wrong-password");
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        Clock.Advance(TimeSpan.FromMinutes(16));

        using var success = await SignageApiFactory.LoginAsync(
            client,
            SignageApiFactory.AdminUsername,
            SignageApiFactory.AdminPassword);
        Assert.Equal(HttpStatusCode.OK, success.StatusCode);

        using var secondClient = await CreateClientAndWaitAsync();
        using var wrong = await SignageApiFactory.LoginAsync(secondClient, "admin", "wrong-password");
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);

        using var afterOneFailure = await SignageApiFactory.LoginAsync(
            secondClient,
            SignageApiFactory.AdminUsername,
            SignageApiFactory.AdminPassword);
        Assert.Equal(HttpStatusCode.OK, afterOneFailure.StatusCode);
    }
}
