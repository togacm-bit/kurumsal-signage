using System.Globalization;
using KurumsalSignage.Api.Auth;
using KurumsalSignage.Application.Audit;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Domain.Identity;

namespace KurumsalSignage.Api.Endpoints;

/// <summary>
/// Denetim kaydı okuma ucu (spec 0016 R-1, R-2, R-4, R-5): yalnız `Yönetici`
/// (<see cref="AuthorizationPolicies.UsersManage"/> = Admin rolü; anonim 401, diğer roller 403).
/// Salt-okunur GET; query parametreleri elle ayrıştırılır ve bozuk istek Türkçe 400 döner.
/// </summary>
public static class AuditLogEndpoints
{
    public static IEndpointRouteBuilder MapAuditLogEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/audit/logs", async (
                HttpContext httpContext,
                AuditLogService auditLogs) =>
            {
                var query = httpContext.Request.Query;

                var page = 1;
                if (query.TryGetValue("page", out var pageValues))
                {
                    if (pageValues.Count != 1
                        || !int.TryParse(
                            pageValues[0],
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out page)
                        || page < 1)
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Geçersiz sayfa numarası.");
                    }
                }

                DateOnly? fromDate = null;
                if (query.TryGetValue("from", out var fromValues))
                {
                    if (fromValues.Count != 1 || !TryParseDate(fromValues[0], out var parsedFrom))
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Tarih YYYY-MM-DD biçiminde olmalıdır.");
                    }

                    fromDate = parsedFrom;
                }

                DateOnly? toDate = null;
                if (query.TryGetValue("to", out var toValues))
                {
                    if (toValues.Count != 1 || !TryParseDate(toValues[0], out var parsedTo))
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Tarih YYYY-MM-DD biçiminde olmalıdır.");
                    }

                    toDate = parsedTo;
                }

                string? action = null;
                if (query.TryGetValue("action", out var actionValues))
                {
                    if (actionValues.Count != 1)
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Geçersiz filtre.");
                    }

                    action = actionValues[0];
                }

                string? entityType = null;
                if (query.TryGetValue("entityType", out var entityTypeValues))
                {
                    if (entityTypeValues.Count != 1)
                    {
                        return Results.Problem(
                            statusCode: StatusCodes.Status400BadRequest,
                            title: "Geçersiz filtre.");
                    }

                    entityType = entityTypeValues[0];
                }

                var result = await auditLogs.ListAsync(
                    Actor(httpContext),
                    action,
                    entityType,
                    fromDate,
                    toDate,
                    page,
                    httpContext.RequestAborted);

                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .RequireAuthorization(AuthorizationPolicies.UsersManage);

        return app;
    }

    private static UserRole Actor(HttpContext httpContext) =>
        httpContext.Items[SessionCookieEvents.CurrentSessionKey] is ValidatedSession validated
            ? validated.User.Role
            : UserRole.Participant;

    private static bool TryParseDate(string? value, out DateOnly date)
    {
        date = default;
        return !string.IsNullOrEmpty(value)
            && DateOnly.TryParseExact(
                value,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out date);
    }

    private static IResult MapError(ServiceError error) => error.Code switch
    {
        "forbidden" => Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: error.Message),
        _ => Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: error.Message)
    };
}
