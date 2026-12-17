using KurumsalSignage.Api.Auth;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.Api.Endpoints;

public sealed record SendSignageAlertRequest(
    string? Level,
    string? Title,
    string? Message,
    double? DurationSeconds);

public static class SignageAlertEndpoints
{
    public static IEndpointRouteBuilder MapSignageAlertEndpoints(this IEndpointRouteBuilder app)
    {
        var alerts = app.MapGroup("/api/signage/alerts");

        alerts.MapGet("/active", async (
                HttpContext httpContext,
                SignageAlertService service) =>
            {
                var result = await service.GetActiveAsync(Actor(httpContext), httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            });

        alerts.MapPost("/", async (
                SendSignageAlertRequest? request,
                HttpContext httpContext,
                SignageAlertService service) =>
            {
                if (request is null)
                {
                    return MapError(SignageErrors.InvalidAlertLevel());
                }

                int? durationSeconds = null;
                if (request.DurationSeconds is not null)
                {
                    var rawDuration = request.DurationSeconds.Value;
                    if (rawDuration != Math.Floor(rawDuration)
                        || rawDuration < int.MinValue
                        || rawDuration > int.MaxValue)
                    {
                        return MapError(SignageErrors.InvalidAlertDuration());
                    }

                    durationSeconds = (int)rawDuration;
                }

                var input = new SignageAlertInput(
                    ParseLevel(request.Level),
                    request.Title,
                    request.Message,
                    durationSeconds);
                var result = await service.SendAsync(Actor(httpContext), input, httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        alerts.MapDelete("/active", async (
                HttpContext httpContext,
                SignageAlertService service) =>
            {
                var result = await service.CancelAsync(Actor(httpContext), httpContext.RequestAborted);
                return result.Succeeded ? Results.NoContent() : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        return app;
    }

    private static SignageAlertLevel? ParseLevel(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)
            || !Enum.TryParse<SignageAlertLevel>(value.Trim(), ignoreCase: true, out var level)
            || !Enum.IsDefined(level))
        {
            return null;
        }

        return level;
    }

    private static UserRole Actor(HttpContext httpContext) =>
        httpContext.Items[SessionCookieEvents.CurrentSessionKey] is ValidatedSession validated
            ? validated.User.Role
            : UserRole.Participant;

    private static IResult MapError(ServiceError error) => error.Code switch
    {
        "forbidden" => Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: error.Message),
        "alert_not_found" => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: error.Message),
        "operation_conflict" => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: error.Message),
        _ => Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: error.Message)
    };
}
