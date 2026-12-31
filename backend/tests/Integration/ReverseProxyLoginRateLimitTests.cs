using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KurumsalSignage.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace KurumsalSignage.IntegrationTests;

[Collection(IdentityCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ReverseProxyLoginRateLimitTests : IdentityTestBase
{
    private const string TrustedProxy = "10.0.0.10";
    private const string UntrustedProxy = "10.0.0.99";
    private string _remoteIp = TrustedProxy;

    public ReverseProxyLoginRateLimitTests(PostgresFixture postgres) : base(postgres)
    {
    }

    protected override SignageApiFactory CreateFactory() =>
        new(ConnectionString)
        {
            LoginPermitLimit = 2,
            SignageSettings = new Dictionary<string, string?>
            {
                ["ReverseProxy:KnownProxies:0"] = TrustedProxy
            },
            TestServices = services =>
            {
                services.AddSingleton<IStartupFilter>(new RemoteIpStartupFilter(() => _remoteIp));
            }
        };

    [Fact]
    public async Task TrustedProxy_PartitionsLoginRateLimitByForwardedClientIp()
    {
        _remoteIp = TrustedProxy;
        var client = await CreateClientAndWaitAsync();

        using (var first = await WrongLoginAsync(client, "203.0.113.1"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);
        }

        using (var second = await WrongLoginAsync(client, "203.0.113.1"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, second.StatusCode);
        }

        using (var blocked = await WrongLoginAsync(client, "203.0.113.1"))
        {
            Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
            using var problem = JsonDocument.Parse(await blocked.Content.ReadAsStringAsync());
            Assert.Equal(
                "Çok fazla giriş denemesi. Lütfen biraz sonra tekrar deneyin.",
                problem.RootElement.GetProperty("title").GetString());
        }

        // Başka bir istemci kendi X-Forwarded-For değeriyle ayrı kovaya düşer.
        using (var otherClient = await WrongLoginAsync(client, "203.0.113.2"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, otherClient.StatusCode);
        }
    }

    [Fact]
    public async Task UntrustedRemote_IgnoresForwardedHeaderSoSpoofingCannotBypassLimit()
    {
        _remoteIp = UntrustedProxy;
        var client = await CreateClientAndWaitAsync();

        using (var first = await WrongLoginAsync(client, "203.0.113.1"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);
        }

        using (var second = await WrongLoginAsync(client, "203.0.113.2"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, second.StatusCode);
        }

        // Güvenilir proxy listesinde olmayan uzak adresten gelen farklı X-Forwarded-For değerleri
        // yok sayılır; tüm denemeler aynı (uzak adres) kovasında sayılır.
        using (var blocked = await WrongLoginAsync(client, "203.0.113.3"))
        {
            Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        }
    }

    private static async Task<HttpResponseMessage> WrongLoginAsync(HttpClient client, string forwardedFor)
    {
        var token = await SignageApiFactory.GetAntiforgeryTokenAsync(client);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new
            {
                username = SignageApiFactory.AdminUsername,
                password = "wrong-password"
            })
        };
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        return await client.SendAsync(request);
    }

    private sealed class RemoteIpStartupFilter(Func<string> remoteIp) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse(remoteIp());
                await nextMiddleware();
            });
            next(app);
        };
    }
}
