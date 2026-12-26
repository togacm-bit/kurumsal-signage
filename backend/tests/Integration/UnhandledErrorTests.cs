using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KurumsalSignage.Api.ErrorHandling;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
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

    [Fact]
    public void Customize_PreservesNonDefaultTitles()
    {
        const string frameworkDefaultTitle = "An error occurred while processing your request.";

        var emptyTitle = Customize(
            new ProblemDetails { Status = StatusCodes.Status500InternalServerError, Title = string.Empty },
            StatusCodes.Status500InternalServerError);
        Assert.Equal(TurkishProblemDetails.UnexpectedErrorTitle, emptyTitle.Title);

        var whitespaceTitle = Customize(
            new ProblemDetails { Status = StatusCodes.Status500InternalServerError, Title = "   " },
            StatusCodes.Status500InternalServerError);
        Assert.Equal(TurkishProblemDetails.UnexpectedErrorTitle, whitespaceTitle.Title);

        var nullTitleWithResponse500 = Customize(
            new ProblemDetails(),
            StatusCodes.Status500InternalServerError);
        Assert.Equal(TurkishProblemDetails.UnexpectedErrorTitle, nullTitleWithResponse500.Title);

        var defaultTitleWithResponse500 = Customize(
            new ProblemDetails { Title = frameworkDefaultTitle },
            StatusCodes.Status500InternalServerError);
        Assert.Equal(TurkishProblemDetails.UnexpectedErrorTitle, defaultTitleWithResponse500.Title);

        var explicit500 = Customize(
            new ProblemDetails { Status = StatusCodes.Status500InternalServerError, Title = "Özel 500 başlığı" },
            StatusCodes.Status500InternalServerError);
        Assert.Equal("Özel 500 başlığı", explicit500.Title);

        var health503 = Customize(
            new ProblemDetails { Status = StatusCodes.Status503ServiceUnavailable, Title = "Sistem geçici olarak kullanılamıyor" },
            StatusCodes.Status503ServiceUnavailable);
        Assert.Equal("Sistem geçici olarak kullanılamıyor", health503.Title);

        var forbidden403 = Customize(
            new ProblemDetails { Status = StatusCodes.Status403Forbidden, Title = "Bu işlem için yetkiniz yok." },
            StatusCodes.Status403Forbidden);
        Assert.Equal("Bu işlem için yetkiniz yok.", forbidden403.Title);

        var invalid400 = Customize(
            new ProblemDetails { Status = StatusCodes.Status400BadRequest, Title = "İstek doğrulanamadı." },
            StatusCodes.Status400BadRequest);
        Assert.Equal("İstek doğrulanamadı.", invalid400.Title);

        var signageTooLarge413 = Customize(
            new ProblemDetails { Status = StatusCodes.Status413PayloadTooLarge, Title = "İçerik boyutu izin verilen sınırı aşıyor." },
            StatusCodes.Status413PayloadTooLarge);
        Assert.Equal("İçerik boyutu izin verilen sınırı aşıyor.", signageTooLarge413.Title);

        var quizTooLarge413 = Customize(
            new ProblemDetails { Status = StatusCodes.Status413PayloadTooLarge, Title = "Dosya boyutu izin verilen sınırı aşıyor." },
            StatusCodes.Status413PayloadTooLarge);
        Assert.Equal("Dosya boyutu izin verilen sınırı aşıyor.", quizTooLarge413.Title);
    }

    private static ProblemDetails Customize(ProblemDetails problemDetails, int responseStatusCode)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Response.StatusCode = responseStatusCode;
        var context = new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problemDetails
        };
        TurkishProblemDetails.Customize(context);
        return context.ProblemDetails;
    }
}
