using Microsoft.AspNetCore.Diagnostics;

namespace KurumsalSignage.Api.ErrorHandling;

/// <summary>
/// İçerik uçlarında gövde sınırı aşımını Türkçe bir 413 <see cref="ProblemDetails"/> yanıtına
/// eşler (plan 0006 A-3): multipart form sınırı <see cref="InvalidDataException"/> /
/// <see cref="IOException"/> olarak, Kestrel gövde sınırı 413 durumlu
/// <see cref="BadHttpRequestException"/> olarak yüzeye çıkar. Quiz import ucu dosya
/// yüklediği için ayrı "Dosya boyutu..." başlığı döner (spec 0025); diğer istisnalar varsayılan
/// işleyiciye düşer.
/// </summary>
public sealed class RequestBodyLimitExceptionHandler : IExceptionHandler
{
    public const string TooLargeTitle = "İçerik boyutu izin verilen sınırı aşıyor.";

    public const string QuizImportTooLargeTitle = "Dosya boyutu izin verilen sınırı aşıyor.";

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var isQuizImport = httpContext.Request.Path.StartsWithSegments("/api/quiz/questions/import");
        if (!httpContext.Request.Path.StartsWithSegments("/api/signage/contents")
            && !isQuizImport)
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
                title: isQuizImport ? QuizImportTooLargeTitle : TooLargeTitle)
            .ExecuteAsync(httpContext);
        return true;
    }
}
