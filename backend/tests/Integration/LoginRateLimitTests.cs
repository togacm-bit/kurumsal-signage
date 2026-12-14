using System.Net;
using KurumsalSignage.IntegrationTests.Fixtures;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class LoginRateLimitTests : IdentityTestBase
{
    public LoginRateLimitTests(PostgresFixture postgres) : base(postgres)
    {
    }

    protected override SignageApiFactory CreateFactory() => new(ConnectionString) { LoginPermitLimit = 3 };

    [Fact]
    public async Task TooManyAttempts_AreThrottled()
    {
        var client = await CreateClientAndWaitAsync();

        HttpResponseMessage? last = null;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            last?.Dispose();
            last = await SignageApiFactory.LoginAsync(client, "admin", "wrong-password");
        }

        using (last)
        {
            Assert.Equal(HttpStatusCode.TooManyRequests, last!.StatusCode);
            using var json = await ReadJsonAsync(last);
            Assert.Equal(
                "Çok fazla giriş denemesi. Lütfen biraz sonra tekrar deneyin.",
                json.RootElement.GetProperty("title").GetString());
        }
    }
}
