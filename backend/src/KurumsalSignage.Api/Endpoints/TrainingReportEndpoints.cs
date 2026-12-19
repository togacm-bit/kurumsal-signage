using KurumsalSignage.Api.Auth;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Reporting;
using KurumsalSignage.Application.Training;

namespace KurumsalSignage.Api.Endpoints;

public static class TrainingReportEndpoints
{
    public static IEndpointRouteBuilder MapTrainingReportEndpoints(this IEndpointRouteBuilder app)
    {
        var reports = app.MapGroup("/api/training/reports");

        reports.MapGet("/sessions", async (HttpContext httpContext, TrainingReportService service) =>
        {
            var actor = Actor(httpContext);
            if (actor is null)
            {
                return Unauthorized();
            }

            var result = await service.ListAsync(actor, httpContext.RequestAborted);
            return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
        });

        reports.MapGet("/sessions/{sessionId}", async (
            string sessionId,
            HttpContext httpContext,
            TrainingReportService service) =>
        {
            var actor = Actor(httpContext);
            if (actor is null)
            {
                return Unauthorized();
            }

            if (!Guid.TryParse(sessionId, out var parsedSessionId))
            {
                return MapError(TrainingReportErrors.InvalidRequest());
            }

            var result = await service.GetDetailAsync(actor, parsedSessionId, httpContext.RequestAborted);
            return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
        });

        reports.MapGet("/sessions/{sessionId}/export", async (
            string sessionId,
            HttpContext httpContext,
            TrainingReportService service) =>
        {
            var actor = Actor(httpContext);
            if (actor is null)
            {
                return Unauthorized();
            }

            if (!Guid.TryParse(sessionId, out var parsedSessionId))
            {
                return MapError(TrainingReportErrors.InvalidRequest());
            }

            var result = await service.ExportAsync(actor, parsedSessionId, httpContext.RequestAborted);
            if (!result.Succeeded)
            {
                return MapError(result.Error!);
            }

            httpContext.Response.Headers["X-Content-Type-Options"] = "nosniff";
            return Results.File(
                result.Value!.Content,
                result.Value.ContentType,
                result.Value.FileName);
        });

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
        "training_report_not_found" => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: error.Message),
        "training_report_invalid_request" => Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: error.Message),
        "operation_conflict" => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: error.Message),
        _ => Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: error.Message)
    };
}
