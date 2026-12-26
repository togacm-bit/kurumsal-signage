using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace KurumsalSignage.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class UnhandledErrorTests
{
    [Fact]
    public async Task UnhandledException_ReturnsTurkish500ProblemDetailsWithoutLeak()
    {
        await using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:Default"] = "Host=127.0.0.1;Port=1;Database=invalid;Username=invalid;Password=invalid;Timeout=1",
                        ["Identity:BootstrapAdmin:Username"] = "admin",
                        ["Identity:BootstrapAdmin:DisplayName"] = "Sistem Yöneticisi",
                        ["Identity:BootstrapAdmin:InitialPassword"] = "admin-pass-123",
                        ["RateLimiting:Login:PermitLimit"] = "10000"
                    });
                });
            });

        using var client = factory.CreateClient();
        var antiforgeryResponse = await client.GetAsync("/api/auth/antiforgery");
        antiforgeryResponse.EnsureSuccessStatusCode();
        using var tokenDocument = JsonDocument.Parse(await antiforgeryResponse.Content.ReadAsStringAsync());
        var token = tokenDocument.RootElement.GetProperty("token").GetString();

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { username = "admin", password = "admin-pass-123" })
        };
        request.Headers.Add("X-XSRF-TOKEN", token);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        using var payload = JsonDocument.Parse(body);
        Assert.Equal("Beklenmeyen bir hata oluştu.", payload.RootElement.GetProperty("title").GetString());
        Assert.DoesNotContain("Npgsql", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", body, StringComparison.Ordinal);
        Assert.DoesNotContain("stackTrace", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("An error occurred", body, StringComparison.Ordinal);
    }
}
