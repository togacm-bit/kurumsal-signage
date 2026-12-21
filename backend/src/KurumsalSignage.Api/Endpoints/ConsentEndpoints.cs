using System.Text.Json;
using KurumsalSignage.Api.Auth;
using KurumsalSignage.Application.Audit;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Domain.Identity;

namespace KurumsalSignage.Api.Endpoints;

/// <summary>
/// Açık rıza uçları (spec 0017 R-1..R-6): `GET /api/consent/me` ve `POST /api/consent/events`
/// personel kullanıcılarına (`Yönetici`, `İSG Sorumlusu`, `Katılımcı`; `Görüntüleyici` 403),
/// `GET /api/consent/records` yalnız `Yönetici`'ye açıktır. Gövde elle ayrıştırılır ve bozuk
/// istek Türkçe 400 döner; mutasyon CSRF korumalıdır.
/// </summary>
public static class ConsentEndpoints
{
    public static IEndpointRouteBuilder MapConsentEndpoints(this IEndpointRouteBuilder app)
    {
        var consent = app.MapGroup("/api/consent");

        consent.MapGet("/me", async (
                HttpContext httpContext,
                ConsentService consentService) =>
            {
                var actor = Actor(httpContext);
                var result = await consentService.GetMyConsentAsync(
                    actor.UserId, actor.Role, httpContext.RequestAborted);

                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            });

        consent.MapPost("/events", async (
                HttpContext httpContext,
                ConsentService consentService) =>
            {
                string? type;
                string? eventName;
                try
                {
                    using var document = await JsonDocument.ParseAsync(
                        httpContext.Request.Body,
                        cancellationToken: httpContext.RequestAborted);
                    var root = document.RootElement;
                    if (root.ValueKind != JsonValueKind.Object
                        || !root.TryGetProperty("type", out var typeElement)
                        || typeElement.ValueKind != JsonValueKind.String
                        || !root.TryGetProperty("event", out var eventElement)
                        || eventElement.ValueKind != JsonValueKind.String)
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: ConsentLogErrors.InvalidRequest().Message);
                    }

                    type = typeElement.GetString();
                    eventName = eventElement.GetString();
                }
                catch (JsonException)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: ConsentLogErrors.InvalidRequest().Message);
                }

                var actor = Actor(httpContext);
                var result = await consentService.SubmitEventAsync(
                    actor.UserId,
                    actor.Role,
                    type,
                    eventName,
                    httpContext.RequestAborted);

                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        consent.MapGet("/records", async (
                HttpContext httpContext,
                ConsentService consentService) =>
            {
                var actor = Actor(httpContext);
                var result = await consentService.ListRecordsAsync(
                    actor.Role, httpContext.RequestAborted);

                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .RequireAuthorization(AuthorizationPolicies.UsersManage);

        return consent;
    }

    private readonly record struct ConsentActor(Guid UserId, UserRole Role);

    // ValidatedSession yoksa boş kimlik + Viewer rolü: servis kimliği boş görüp rolden bağımsız 403 döner.
    private static ConsentActor Actor(HttpContext httpContext) =>
        httpContext.Items[SessionCookieEvents.CurrentSessionKey] is ValidatedSession validated
            ? new ConsentActor(validated.User.Id, validated.User.Role)
            : new ConsentActor(Guid.Empty, UserRole.Viewer);

    private static IResult MapError(ServiceError error) => error.Code switch
    {
        "forbidden" => Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: error.Message),
        _ => Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: error.Message)
    };
}
