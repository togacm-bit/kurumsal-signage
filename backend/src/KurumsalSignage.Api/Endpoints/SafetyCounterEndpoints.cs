using System.Globalization;
using KurumsalSignage.Api.Auth;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Domain.Identity;

namespace KurumsalSignage.Api.Endpoints;

public sealed record AddAccidentRequest(string Date, string? Description);

public sealed record UpdateSignageSettingsRequest(string? CounterStartDate, string InfoText);

public static class SafetyCounterEndpoints
{
    public static IEndpointRouteBuilder MapSafetyCounterEndpoints(this IEndpointRouteBuilder app)
    {
        var signage = app.MapGroup("/api/signage");

        // Ekran payload'u: FallbackPolicy kimlik doğrulama ister; rol denetimi serviste
        // (Permission.ViewContent — tüm rollerde var). Plan 0003, 4. adım.
        signage.MapGet("/screen", async (
                HttpContext httpContext,
                SafetyCounterService safetyCounter) =>
            {
                var result = await safetyCounter.GetScreenStateAsync(
                    Actor(httpContext), httpContext.RequestAborted);

                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            });

        signage.MapGet("/accidents", async (
                HttpContext httpContext,
                SafetyCounterService safetyCounter) =>
            {
                var result = await safetyCounter.ListAccidentsAsync(
                    Actor(httpContext), httpContext.RequestAborted);

                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            });

        signage.MapPost("/accidents", async (
                AddAccidentRequest request,
                HttpContext httpContext,
                SafetyCounterService safetyCounter) =>
            {
                if (!TryParseDate(request.Date, out var date))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: "Kaza tarihi YYYY-MM-DD biçiminde olmalıdır.");
                }

                var result = await safetyCounter.AddAccidentAsync(
                    Actor(httpContext),
                    date,
                    request.Description,
                    httpContext.RequestAborted);

                return result.Succeeded
                    ? Results.Created($"/api/signage/accidents/{result.Value!.Id}", result.Value)
                    : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        signage.MapGet("/settings", async (
                HttpContext httpContext,
                SafetyCounterService safetyCounter) =>
            {
                var result = await safetyCounter.GetSettingsAsync(
                    Actor(httpContext), httpContext.RequestAborted);

                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            });

        signage.MapPut("/settings", async (
                UpdateSignageSettingsRequest request,
                HttpContext httpContext,
                SafetyCounterService safetyCounter) =>
            {
                DateOnly? startDate = null;
                if (!string.IsNullOrWhiteSpace(request.CounterStartDate))
                {
                    if (!TryParseDate(request.CounterStartDate, out var parsed))
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Başlangıç günü YYYY-MM-DD biçiminde olmalıdır.");
                    }

                    startDate = parsed;
                }

                var result = await safetyCounter.UpdateSettingsAsync(
                    Actor(httpContext),
                    startDate,
                    request.InfoText,
                    httpContext.RequestAborted);

                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        return app;
    }

    private static UserRole Actor(HttpContext httpContext) =>
        httpContext.Items[SessionCookieEvents.CurrentSessionKey] is ValidatedSession validated
            ? validated.User.Role
            : UserRole.Participant;

    private static bool TryParseDate(string value, out DateOnly date) =>
        DateOnly.TryParseExact(
            value,
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out date);

    private static IResult MapError(ServiceError error) => error.Code switch
    {
        "forbidden" => Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: error.Message),
        _ => Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: error.Message)
    };
}
