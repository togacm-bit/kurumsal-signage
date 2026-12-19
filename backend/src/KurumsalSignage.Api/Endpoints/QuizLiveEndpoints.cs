using KurumsalSignage.Api.Auth;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Quiz;

namespace KurumsalSignage.Api.Endpoints;

public sealed record StartQuizLiveHttpRequest(List<Guid>? QuestionIds);

public sealed record SubmitQuizLiveAnswerHttpRequest(Guid QuestionId, int SelectedOptionIndex);

public static class QuizLiveEndpoints
{
    public static IEndpointRouteBuilder MapQuizLiveEndpoints(this IEndpointRouteBuilder app)
    {
        var live = app.MapGroup("/api/quiz/live");

        live.MapGet("/trainer/current", async (HttpContext httpContext, QuizLiveService service) =>
        {
            var actor = Actor(httpContext);
            if (actor is null)
            {
                return Unauthorized();
            }

            var result = await service.GetTrainerCurrentAsync(actor, httpContext.RequestAborted);
            return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
        });

        live.MapPost("/sessions", async (
                StartQuizLiveHttpRequest? request,
                HttpContext httpContext,
                QuizLiveService service) =>
            {
                var actor = Actor(httpContext);
                if (actor is null)
                {
                    return Unauthorized();
                }

                var result = await service.StartAsync(
                    actor,
                    new QuizLiveStartRequest(request?.QuestionIds),
                    httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        live.MapPost("/sessions/active/question/close", async (
                HttpContext httpContext,
                QuizLiveService service) =>
            {
                var actor = Actor(httpContext);
                if (actor is null)
                {
                    return Unauthorized();
                }

                var result = await service.CloseQuestionAsync(actor, httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        live.MapPost("/sessions/active/question/next", async (
                HttpContext httpContext,
                QuizLiveService service) =>
            {
                var actor = Actor(httpContext);
                if (actor is null)
                {
                    return Unauthorized();
                }

                var result = await service.OpenNextAsync(actor, httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        live.MapPost("/sessions/active/end", async (
                HttpContext httpContext,
                QuizLiveService service) =>
            {
                var actor = Actor(httpContext);
                if (actor is null)
                {
                    return Unauthorized();
                }

                var result = await service.EndAsync(actor, httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        live.MapGet("/participant/current", async (HttpContext httpContext, QuizLiveService service) =>
        {
            var actor = Actor(httpContext);
            if (actor is null)
            {
                return Unauthorized();
            }

            var result = await service.GetParticipantCurrentAsync(actor, httpContext.RequestAborted);
            return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
        });

        live.MapPost("/participant/join", async (HttpContext httpContext, QuizLiveService service) =>
            {
                var actor = Actor(httpContext);
                if (actor is null)
                {
                    return Unauthorized();
                }

                var result = await service.JoinAsync(actor, httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        live.MapPost("/participant/answers", async (
                SubmitQuizLiveAnswerHttpRequest? request,
                HttpContext httpContext,
                QuizLiveService service) =>
            {
                var actor = Actor(httpContext);
                if (actor is null)
                {
                    return Unauthorized();
                }

                var result = await service.SubmitAnswerAsync(
                    actor,
                    request is null
                        ? null
                        : new QuizLiveAnswerRequest(request.QuestionId, request.SelectedOptionIndex),
                    httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        return app;
    }

    private static QuizLiveActor? Actor(HttpContext httpContext) =>
        httpContext.Items[SessionCookieEvents.CurrentSessionKey] is ValidatedSession validated
            ? new QuizLiveActor(validated.User.Id, validated.User.DisplayName, validated.User.Role)
            : null;

    private static IResult Unauthorized() =>
        Results.Problem(
            statusCode: StatusCodes.Status401Unauthorized,
            title: "Bu işlem için oturum açmanız gerekir.");

    private static IResult MapError(ServiceError error) => error.Code switch
    {
        "forbidden" => Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: error.Message),
        "quiz_live_empty_selection" or "quiz_live_too_many_questions" or "quiz_live_duplicate_question"
            or "quiz_live_question_not_found" or "quiz_live_invalid_option" or "quiz_live_invalid_request" =>
            Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: error.Message),
        "quiz_live_already_active" or "quiz_live_no_active" or "quiz_live_not_joined"
            or "quiz_live_already_answered" or "quiz_live_question_closed" or "quiz_live_invalid_state"
            or "operation_conflict" =>
            Results.Problem(statusCode: StatusCodes.Status409Conflict, title: error.Message),
        _ => Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: error.Message)
    };
}
