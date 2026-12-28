using System.Text.Json;
using KurumsalSignage.Api.Auth;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Training;
using KurumsalSignage.Domain.Identity;

namespace KurumsalSignage.Api.Endpoints;

public static class TrainingMediaEndpoints
{
    public static IEndpointRouteBuilder MapTrainingMediaEndpoints(this IEndpointRouteBuilder app)
    {
        var media = app.MapGroup("/api/training/media");

        media.MapGet("/current", async (HttpContext httpContext, TrainingMediaService service) =>
        {
            var actor = Actor(httpContext);
            if (actor is null)
            {
                return Unauthorized();
            }

            var result = await service.GetCurrentAsync(actor, httpContext.RequestAborted);
            return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
        });

        media.MapPost("/channel/open", async (HttpContext httpContext, TrainingMediaService service) =>
            {
                var actor = Actor(httpContext);
                if (actor is null)
                {
                    return Unauthorized();
                }

                var result = await service.OpenChannelAsync(actor, httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        media.MapPost("/channel/close", async (HttpContext httpContext, TrainingMediaService service) =>
            {
                var actor = Actor(httpContext);
                if (actor is null)
                {
                    return Unauthorized();
                }

                var result = await service.CloseChannelAsync(actor, httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        media.MapPost("/floor/request", async (HttpContext httpContext, TrainingMediaService service) =>
            {
                var actor = Actor(httpContext);
                if (actor is null)
                {
                    return Unauthorized();
                }

                var result = await service.RequestFloorAsync(actor, httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        media.MapPost("/floor/withdraw", async (HttpContext httpContext, TrainingMediaService service) =>
            {
                var actor = Actor(httpContext);
                if (actor is null)
                {
                    return Unauthorized();
                }

                var result = await service.WithdrawFloorAsync(actor, httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        media.MapPost("/floor/grant", async (HttpContext httpContext, TrainingMediaService service) =>
            {
                var actor = Actor(httpContext);
                if (actor is null)
                {
                    return Unauthorized();
                }

                var target = await ReadUserIdAsync(httpContext.Request);
                if (target is null)
                {
                    return MapError(TrainingMediaErrors.InvalidRequest());
                }

                var result = await service.GrantFloorAsync(actor, target.Value, httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        media.MapPost("/floor/revoke", async (HttpContext httpContext, TrainingMediaService service) =>
            {
                var actor = Actor(httpContext);
                if (actor is null)
                {
                    return Unauthorized();
                }

                var target = await ReadUserIdAsync(httpContext.Request);
                if (target is null)
                {
                    return MapError(TrainingMediaErrors.InvalidRequest());
                }

                var result = await service.RevokeFloorAsync(actor, target.Value, httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        media.MapPost("/consent/check", async (HttpContext httpContext, TrainingMediaService service) =>
            {
                var actor = Actor(httpContext);
                if (actor is null)
                {
                    return Unauthorized();
                }

                var mediaType = await ReadStringPropertyAsync(httpContext.Request, "mediaType");
                var result = await service.CheckConsentAsync(actor, mediaType, httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        media.MapPost("/token", async (HttpContext httpContext, TrainingMediaService service) =>
            {
                var actor = Actor(httpContext);
                if (actor is null)
                {
                    return Unauthorized();
                }

                var request = await ReadTokenRequestAsync(httpContext.Request);
                if (request is null)
                {
                    return MapError(TrainingMediaErrors.InvalidRequest());
                }

                var result = await service.GetTokenAsync(actor, request, httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        return app;
    }

    private static async Task<Guid?> ReadUserIdAsync(HttpRequest request)
    {
        var raw = await ReadStringPropertyAsync(request, "userId");
        return Guid.TryParse(raw, out var id) && id != Guid.Empty ? id : null;
    }

    private static async Task<string?> ReadStringPropertyAsync(HttpRequest request, string propertyName)
    {
        try
        {
            using var document = await JsonDocument.ParseAsync(request.Body, cancellationToken: request.HttpContext.RequestAborted);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty(propertyName, out var value)
                || value.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            return value.GetString();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static async Task<TrainingMediaTokenRequest?> ReadTokenRequestAsync(HttpRequest request)
    {
        try
        {
            using var document = await JsonDocument.ParseAsync(request.Body, cancellationToken: request.HttpContext.RequestAborted);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            string? room = null;
            string? participantUserId = null;
            if (document.RootElement.TryGetProperty("room", out var roomValue) && roomValue.ValueKind == JsonValueKind.String)
            {
                room = roomValue.GetString();
            }

            if (document.RootElement.TryGetProperty("participantUserId", out var userValue))
            {
                if (userValue.ValueKind == JsonValueKind.String)
                {
                    participantUserId = userValue.GetString();
                }
                else if (userValue.ValueKind != JsonValueKind.Null)
                {
                    return null;
                }
            }

            return new TrainingMediaTokenRequest(room, participantUserId);
        }
        catch (JsonException)
        {
            return null;
        }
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
        "media_unavailable" => Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: error.Message),
        "media_consent_required" or "media_channel_closed" or "floor_request_not_found"
            or "floor_not_granted" or "not_joined" or "operation_conflict" =>
            Results.Problem(statusCode: StatusCodes.Status409Conflict, title: error.Message),
        _ => Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: error.Message)
    };
}
