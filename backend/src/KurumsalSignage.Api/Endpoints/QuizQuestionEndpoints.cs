using KurumsalSignage.Api.Auth;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Quiz;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Quiz;

namespace KurumsalSignage.Api.Endpoints;

public sealed record QuizQuestionRequest(
    string? Text,
    List<string?>? Options,
    string? CorrectAnswer,
    double? DurationSeconds);

public static class QuizQuestionEndpoints
{
    public static IEndpointRouteBuilder MapQuizQuestionEndpoints(this IEndpointRouteBuilder app)
    {
        var questions = app.MapGroup("/api/quiz/questions");

        questions.MapGet("/", async (HttpContext httpContext, QuizQuestionService service) =>
        {
            var actor = Actor(httpContext);
            if (actor is null)
            {
                return Unauthorized();
            }

            var result = await service.ListAsync(actor.Value, httpContext.RequestAborted);
            return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
        });

        questions.MapGet("/template", (HttpContext httpContext, QuizQuestionService service) =>
        {
            var actor = Actor(httpContext);
            if (actor is null)
            {
                return Unauthorized();
            }

            var result = service.GetTemplate(actor.Value);
            if (!result.Succeeded)
            {
                return MapError(result.Error!);
            }

            httpContext.Response.Headers["X-Content-Type-Options"] = "nosniff";
            return Results.File(
                result.Value!,
                QuizQuestionRules.ExcelContentType,
                QuizQuestionRules.TemplateFileName);
        });

        questions.MapPost("/", async (
                QuizQuestionRequest? request,
                HttpContext httpContext,
                QuizQuestionService service) =>
            {
                var actor = Actor(httpContext);
                if (actor is null)
                {
                    return Unauthorized();
                }

                if (!TryParseDuration(request?.DurationSeconds, out var durationSeconds, out var durationError))
                {
                    return MapError(durationError!);
                }

                var input = new QuizQuestionInput(
                    request?.Text,
                    request?.Options,
                    request?.CorrectAnswer,
                    durationSeconds);
                var result = await service.CreateAsync(actor.Value, input, httpContext.RequestAborted);
                return result.Succeeded
                    ? Results.Created($"/api/quiz/questions/{result.Value!.Id}", result.Value)
                    : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        questions.MapPut("/{id:guid}", async (
                Guid id,
                QuizQuestionRequest? request,
                HttpContext httpContext,
                QuizQuestionService service) =>
            {
                var actor = Actor(httpContext);
                if (actor is null)
                {
                    return Unauthorized();
                }

                if (!TryParseDuration(request?.DurationSeconds, out var durationSeconds, out var durationError))
                {
                    return MapError(durationError!);
                }

                var input = new QuizQuestionInput(
                    request?.Text,
                    request?.Options,
                    request?.CorrectAnswer,
                    durationSeconds);
                var result = await service.UpdateAsync(actor.Value, id, input, httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        questions.MapDelete("/{id:guid}", async (
                Guid id,
                HttpContext httpContext,
                QuizQuestionService service) =>
            {
                var actor = Actor(httpContext);
                if (actor is null)
                {
                    return Unauthorized();
                }

                var result = await service.DeleteAsync(actor.Value, id, httpContext.RequestAborted);
                return result.Succeeded ? Results.NoContent() : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        questions.MapPost("/import", async (HttpContext httpContext, QuizQuestionService service) =>
            {
                var actor = Actor(httpContext);
                if (actor is null)
                {
                    return Unauthorized();
                }

                if (!httpContext.Request.HasFormContentType)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "İstek çok parçalı form verisi içermelidir.");
                }

                var form = await httpContext.Request.ReadFormAsync(httpContext.RequestAborted);
                var formFile = form.Files.GetFile("file");
                if (formFile is { Length: 0 } && string.IsNullOrEmpty(formFile.FileName))
                {
                    formFile = null;
                }

                var upload = formFile is null
                    ? null
                    : new QuizFileUpload(
                        () => formFile.OpenReadStream(),
                        formFile.Length,
                        formFile.ContentType);
                var outcome = await service.ImportAsync(actor.Value, upload, httpContext.RequestAborted);
                if (outcome.Succeeded)
                {
                    return Results.Ok(new QuizImportResponse(outcome.ImportedCount));
                }

                if (outcome.Error is not null)
                {
                    return MapError(outcome.Error);
                }

                return Results.Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Excel içe aktarılamadı.",
                    extensions: new Dictionary<string, object?> { ["errors"] = outcome.RowErrors });
            })
            .DisableAntiforgery()
            .AddEndpointFilter<AntiforgeryEndpointFilter>()
            .AddEndpointFilter<QuizImportBodyLimitEndpointFilter>();

        return app;
    }

    private static bool TryParseDuration(double? raw, out int? durationSeconds, out ServiceError? error)
    {
        durationSeconds = null;
        error = null;
        if (raw is null)
        {
            return true;
        }

        var value = raw.Value;
        if (double.IsNaN(value)
            || double.IsInfinity(value)
            || value != Math.Floor(value)
            || value < QuizQuestion.MinDurationSeconds
            || value > QuizQuestion.MaxDurationSeconds)
        {
            error = QuizErrors.InvalidDuration();
            return false;
        }

        durationSeconds = (int)value;
        return true;
    }

    private static UserRole? Actor(HttpContext httpContext) =>
        httpContext.Items[SessionCookieEvents.CurrentSessionKey] is ValidatedSession validated
            ? validated.User.Role
            : null;

    private static IResult Unauthorized() =>
        Results.Problem(
            statusCode: StatusCodes.Status401Unauthorized,
            title: "Bu işlem için oturum açmanız gerekir.");

    private static IResult MapError(ServiceError error) => error.Code switch
    {
        "forbidden" => Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: error.Message),
        "quiz_question_not_found" => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: error.Message),
        "operation_conflict" => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: error.Message),
        "quiz_import_file_too_large" =>
            Results.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: error.Message),
        _ => Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: error.Message)
    };
}
