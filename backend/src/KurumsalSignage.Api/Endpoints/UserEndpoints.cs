using KurumsalSignage.Api.Auth;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Domain.Identity;

namespace KurumsalSignage.Api.Endpoints;

public sealed record CreateUserRequest(
    string Username,
    string DisplayName,
    string Role,
    string TemporaryPassword);

public sealed record ChangeRoleRequest(string Role);

public sealed record ResetPasswordRequest(string TemporaryPassword);

public static class UserEndpoints
{
    public static IEndpointRouteBuilder MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        var users = app.MapGroup("/api/users")
            .RequireAuthorization(AuthorizationPolicies.UsersManage);

        users.MapGet("/", async (
                HttpContext httpContext,
                UserManagementService management) =>
            {
                var actor = Actor(httpContext);
                var result = await management.ListAsync(actor, httpContext.RequestAborted);
                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            });

        users.MapPost("/", async (
                CreateUserRequest request,
                HttpContext httpContext,
                UserManagementService management) =>
            {
                if (!TryParseRole(request.Role, out var role))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: IdentityErrors.InvalidRole().Message);
                }

                var result = await management.CreateAsync(
                    Actor(httpContext),
                    request.Username,
                    request.DisplayName,
                    role,
                    request.TemporaryPassword,
                    httpContext.RequestAborted);

                return result.Succeeded
                    ? Results.Created($"/api/users/{result.Value!.Id}", result.Value)
                    : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        users.MapPatch("/{id:guid}/role", async (
                Guid id,
                ChangeRoleRequest request,
                HttpContext httpContext,
                UserManagementService management) =>
            {
                if (!TryParseRole(request.Role, out var role))
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: IdentityErrors.InvalidRole().Message);
                }

                var result = await management.ChangeRoleAsync(
                    Actor(httpContext),
                    id,
                    role,
                    httpContext.RequestAborted);

                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        users.MapPost("/{id:guid}/reset-password", async (
                Guid id,
                ResetPasswordRequest request,
                HttpContext httpContext,
                UserManagementService management) =>
            {
                var result = await management.ResetPasswordAsync(
                    Actor(httpContext),
                    id,
                    request.TemporaryPassword,
                    httpContext.RequestAborted);

                return result.Succeeded ? Results.NoContent() : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        users.MapPost("/{id:guid}/deactivate", async (
                Guid id,
                HttpContext httpContext,
                UserManagementService management) =>
            {
                var result = await management.DeactivateAsync(
                    Actor(httpContext),
                    id,
                    httpContext.RequestAborted);

                return result.Succeeded ? Results.NoContent() : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        users.MapGet("/{id:guid}/sessions", async (
                Guid id,
                HttpContext httpContext,
                UserManagementService management) =>
            {
                var result = await management.ListSessionsAsync(
                    Actor(httpContext),
                    id,
                    httpContext.RequestAborted);

                return result.Succeeded ? Results.Ok(result.Value) : MapError(result.Error!);
            });

        users.MapPost("/{id:guid}/sessions/{sessionId:guid}/revoke", async (
                Guid id,
                Guid sessionId,
                HttpContext httpContext,
                UserManagementService management) =>
            {
                var result = await management.RevokeSessionAsync(
                    Actor(httpContext),
                    id,
                    sessionId,
                    httpContext.RequestAborted);

                return result.Succeeded ? Results.NoContent() : MapError(result.Error!);
            })
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        return app;
    }

    private static UserRole Actor(HttpContext httpContext) =>
        httpContext.Items[SessionCookieEvents.CurrentSessionKey] is ValidatedSession validated
            ? validated.User.Role
            : UserRole.Participant;

    private static bool TryParseRole(string value, out UserRole role) =>
        Enum.TryParse(value, ignoreCase: true, out role) && Enum.IsDefined(role);

    private static IResult MapError(ServiceError error) => error.Code switch
    {
        "forbidden" => Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: error.Message),
        "user_not_found" or "session_not_found" =>
            Results.Problem(statusCode: StatusCodes.Status404NotFound, title: error.Message),
        _ => Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: error.Message)
    };
}
