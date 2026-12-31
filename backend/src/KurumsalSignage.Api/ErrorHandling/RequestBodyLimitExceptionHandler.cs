using Microsoft.AspNetCore.Diagnostics;

namespace KurumsalSignage.Api.ErrorHandling;

/// <summary>
/// İçerik uçlarında gövde sınırı aşımını Türkçe bir 413 <see cref="ProblemDetails"/> yanıtına
/// eşler (plan 0006 A-3): multipart form sınırı <see cref="InvalidDataException"/> /
/// <see cref="IOException"/> olarak, Kestrel gövde sınırı 413 durumlu
/// <see cref="BadHttpRequestException"/> olarak yüzeye çıkar. Quiz Excel içe aktarma ucu dosya
/// yüklediği için kendi dosya başlığını alır (B-14). Diğer istisnalar varsayılan işleyiciye düşer.
/// </summary>
public sealed class RequestBodyLimitExceptionHandler : IExceptionHandler
{
    public const string TooLargeTitle = "İçerik boyutu izin verilen sınırı aşıyor.";

    public const string QuizTooLargeTitle = "Dosya boyutu izin verilen sınırı aşıyor.";

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var isSignageContent = httpContext.Request.Path.StartsWithSegments("/api/signage/contents");
        var isQuizImport = httpContext.Request.Path.StartsWithSegments("/api/quiz/questions/import");
        if (!isSignageContent && !isQuizImport)
        {
            return false;
        }

        var isBodyTooLarge = exception switch
        {
            BadHttpRequestException badRequest =>
                badRequest.StatusCode == StatusCodes.Status413PayloadTooLarge,
            InvalidDataException => true,
            IOException => true,
            _ => false
        };

        if (!isBodyTooLarge || httpContext.Response.HasStarted)
        {
            return false;
        }

        httpContext.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
        await Results.Problem(
                statusCode: StatusCodes.Status413PayloadTooLarge,
                title: isQuizImport ? QuizTooLargeTitle : TooLargeTitle)
            .ExecuteAsync(httpContext);
        return true;
    }
}
