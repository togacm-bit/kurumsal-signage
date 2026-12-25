using System.Text.Json;
using KurumsalSignage.Api.ErrorHandling;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace KurumsalSignage.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class RequestBodyLimitHandlerTests
{
    private static async Task<(bool Handled, int StatusCode, string? MediaType, JsonElement Body)> ExecuteAsync(
        string path,
        Exception exception)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddProblemDetails();
        var context = new DefaultHttpContext
        {
            RequestServices = services.BuildServiceProvider()
        };
        context.Request.Path = path;
        var responseBody = new MemoryStream();
        context.Response.Body = responseBody;

        var handled = await new RequestBodyLimitExceptionHandler()
            .TryHandleAsync(context, exception, CancellationToken.None);

        responseBody.Position = 0;
        var json = default(JsonElement);
        if (responseBody.Length > 0)
        {
            using var document = await JsonDocument.ParseAsync(responseBody);
            json = document.RootElement.Clone();
        }

        var mediaType = context.Response.ContentType?.Split(';')[0].Trim();
        return (handled, context.Response.StatusCode, mediaType, json);
    }

    [Fact]
    public async Task QuizImport_Kestrel413_UsesDosyaTitle()
    {
        var result = await ExecuteAsync(
            "/api/quiz/questions/import",
            new BadHttpRequestException("İstek gövdesi çok büyük.", StatusCodes.Status413PayloadTooLarge));

        Assert.True(result.Handled);
        Assert.Equal(StatusCodes.Status413PayloadTooLarge, result.StatusCode);
        Assert.Equal("application/problem+json", result.MediaType);
        Assert.Equal(
            "Dosya boyutu izin verilen sınırı aşıyor.",
            result.Body.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Signage413_KeepsIcerikTitle()
    {
        var result = await ExecuteAsync(
            "/api/signage/contents",
            new BadHttpRequestException("İstek gövdesi çok büyük.", StatusCodes.Status413PayloadTooLarge));

        Assert.True(result.Handled);
        Assert.Equal(StatusCodes.Status413PayloadTooLarge, result.StatusCode);
        Assert.Equal("application/problem+json", result.MediaType);
        Assert.Equal(
            "İçerik boyutu izin verilen sınırı aşıyor.",
            result.Body.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Non413Exception_IsNotHandled()
    {
        var result = await ExecuteAsync("/api/quiz/questions/import", new InvalidOperationException("boom"));

        Assert.False(result.Handled);
        Assert.Equal(StatusCodes.Status200OK, result.StatusCode);
        Assert.Equal(JsonValueKind.Undefined, result.Body.ValueKind);
    }
}
