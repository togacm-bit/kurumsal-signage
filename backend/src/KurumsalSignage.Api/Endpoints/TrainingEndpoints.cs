using KurumsalSignage.Api.Auth;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Training;

namespace KurumsalSignage.Api.Endpoints;

public sealed record StartTrainingSessionRequest(
    string? Title,
    string? Description,
    List<string>? EquipmentIds);

public static class TrainingEndpoints
{
    public static IEndpointRouteBuilder MapTrainingEndpoints(this IEndpointRouteBuilder app)
    {
        var training = app.MapGroup("/api/training");

        training.MapGet("/equipment", (HttpContext httpContext, TrainingService service) =>
        {
            var actor = Actor(httpContext);
            if (actor is null)
            {
                return Unauthorized();
            }

            var result = service.GetEquipment(actor.Role);
            return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
        });

        training.MapGet("/sessions/current", async (HttpContext httpContext, TrainingService service) =>
        {
            var actor = Actor(httpContext);
            if (actor is null)
            {
                return Unauthorized();
            }

            var result = await service.GetTrainerCurrentAsync(actor, httpContext.RequestAborted);
            return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
        });

        training.MapPost("/sessions", async (
                StartTrainingSessionRequest? request,
                HttpContext httpContext,
                TrainingService service) =>
            {
                var actor = Actor(httpContext);
                if (actor is null)
                {
                    return Unauthorized();
                }

                var input = new TrainingSessionInput(
                    request?.Title,
                    request?.Description,
                    request?.EquipmentIds);
                var result = await service.StartSessionAsync(actor, input, httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        training.MapPost("/sessions/active/end", async (HttpContext httpContext, TrainingService service) =>
            {
                var actor = Actor(httpContext);
                if (actor is null)
                {
                    return Unauthorized();
                }

                var result = await service.EndSessionAsync(actor, httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        training.MapGet("/participation/current", async (HttpContext httpContext, TrainingService service) =>
        {
            var actor = Actor(httpContext);
            if (actor is null)
            {
                return Unauthorized();
            }

            var result = await service.GetParticipantCurrentAsync(actor, httpContext.RequestAborted);
            return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
        });

        training.MapPost("/participation/join", async (HttpContext httpContext, TrainingService service) =>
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

        training.MapPost("/participation/leave", async (HttpContext httpContext, TrainingService service) =>
            {
                var actor = Actor(httpContext);
                if (actor is null)
                {
                    return Unauthorized();
                }

                var result = await service.LeaveAsync(actor, httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        return app;
    }

    private static TrainingActor? Actor(HttpContext httpContext) =>
        httpContext.Items[SessionCookieEvents.CurrentSessionKey] is ValidatedSession validated
            ? new TrainingActor(validated.User.Id, validated.User.DisplayName, validated.User.Role)
            : null;

    private static IResult Unauthorized() =>
        Results.Problem(
            statusCode: StatusCodes.Status401Unauthorized,
            title: "Bu işlem için oturum açmanız gerekir.");

    private static IResult MapError(ServiceError error) => error.Code switch
    {
        "forbidden" => Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: error.Message),
        "session_not_found" => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: error.Message),
        "already_active" or "already_joined" or "not_joined" or "operation_conflict" =>
            Results.Problem(statusCode: StatusCodes.Status409Conflict, title: error.Message),
        _ => Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: error.Message)
    };
}
