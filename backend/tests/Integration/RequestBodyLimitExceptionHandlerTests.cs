using System.Text.Json;
using KurumsalSignage.Api.ErrorHandling;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace KurumsalSignage.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class RequestBodyLimitExceptionHandlerTests
{
    private const string SignageTooLargeTitle = "İçerik boyutu izin verilen sınırı aşıyor.";
    private const string QuizTooLargeTitle = "Dosya boyutu izin verilen sınırı aşıyor.";

    private static async Task<(bool Handled, int StatusCode, string? Title)> HandleAsync(
        string path,
        Exception exception)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddProblemDetails();
        await using var provider = services.BuildServiceProvider();
        var httpContext = new DefaultHttpContext { RequestServices = provider };
        httpContext.Request.Path = path;
        httpContext.Response.Body = new MemoryStream();

        var handler = new RequestBodyLimitExceptionHandler();
        var handled = await handler.TryHandleAsync(httpContext, exception, CancellationToken.None);
        if (!handled)
        {
            return (false, httpContext.Response.StatusCode, null);
        }

        httpContext.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(httpContext.Response.Body);
        return (true, httpContext.Response.StatusCode, document.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task SignageContentBodyLimit_UsesContentTitle()
    {
        var result = await HandleAsync(
            "/api/signage/contents",
            new BadHttpRequestException("too large", StatusCodes.Status413PayloadTooLarge));

        Assert.True(result.Handled);
        Assert.Equal(StatusCodes.Status413PayloadTooLarge, result.StatusCode);
        Assert.Equal(SignageTooLargeTitle, result.Title);
    }

    [Fact]
    public async Task QuizImportBodyLimit_UsesFileTitle()
    {
        var result = await HandleAsync(
            "/api/quiz/questions/import",
            new BadHttpRequestException("too large", StatusCodes.Status413PayloadTooLarge));

        Assert.True(result.Handled);
        Assert.Equal(StatusCodes.Status413PayloadTooLarge, result.StatusCode);
        Assert.Equal(QuizTooLargeTitle, result.Title);
    }

    [Fact]
    public async Task QuizImportMultipartFormLimit_UsesFileTitle()
    {
        var result = await HandleAsync(
            "/api/quiz/questions/import",
            new InvalidDataException("multipart body length limit exceeded"));

        Assert.True(result.Handled);
        Assert.Equal(StatusCodes.Status413PayloadTooLarge, result.StatusCode);
        Assert.Equal(QuizTooLargeTitle, result.Title);
    }

    [Fact]
    public async Task UnrelatedPathOrException_IsNotHandled()
    {
        var unrelatedPath = await HandleAsync(
            "/api/users",
            new BadHttpRequestException("too large", StatusCodes.Status413PayloadTooLarge));
        Assert.False(unrelatedPath.Handled);

        var unrelatedException = await HandleAsync(
            "/api/quiz/questions/import",
            new InvalidOperationException("other"));
        Assert.False(unrelatedException.Handled);
    }
}
