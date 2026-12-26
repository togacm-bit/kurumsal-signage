using System.Security.Claims;
using KurumsalSignage.Api.Auth;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Domain.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using AppAuthenticationService = KurumsalSignage.Application.Identity.AuthenticationService;

namespace KurumsalSignage.Api.Endpoints;

public sealed record LoginRequest(string Username, string Password);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public static class AuthEndpoints
{
    private const string LoginRateLimitPolicy = "login";

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/auth/antiforgery", (HttpContext httpContext, IAntiforgery antiforgery) =>
            {
                var tokens = antiforgery.GetAndStoreTokens(httpContext);
                return Results.Ok(new { token = tokens.RequestToken });
            })
            .AllowAnonymous();

        app.MapPost("/api/auth/login", async (
                LoginRequest request,
                HttpContext httpContext,
                AppAuthenticationService authentication,
                TimeProvider clock) =>
            {
                var result = await authentication.LoginAsync(
                    request.Username,
                    request.Password,
                    httpContext.RequestAborted);

                if (!result.Succeeded || result.User is null || result.SessionId is null)
                {
                    return Results.Problem(
                        statusCode: StatusCodes.Status401Unauthorized,
                        title: AppAuthenticationService.GenericLoginError);
                }

                var claims = new List<Claim>
                {
                    new(ClaimTypes.NameIdentifier, result.User.Id.ToString()),
                    new(ClaimTypes.Name, result.User.Username),
                    new(ClaimTypes.Role, result.User.Role.ToString()),
                    new(SessionCookieEvents.SessionIdClaim, result.SessionId.Value.ToString())
                };

                var isViewer = result.User.Role == UserRole.Viewer;
                var now = clock.GetUtcNow();
                await httpContext.SignInAsync(
                    AuthorizationPolicies.SessionScheme,
                    new ClaimsPrincipal(new ClaimsIdentity(claims, AuthorizationPolicies.SessionScheme)),
                    new AuthenticationProperties
                    {
                        IsPersistent = isViewer,
                        ExpiresUtc = isViewer
                            ? now.AddYears(10)
                            : SessionPolicy.ExpiresAt(result.User.Role, now)
                    });

                return Results.Ok(new
                {
                    user = result.User,
                    mustChangePassword = result.User.MustChangePassword
                });
            })
            .AllowAnonymous()
            .RequireRateLimiting(LoginRateLimitPolicy)
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        app.MapPost("/api/auth/logout", async (HttpContext httpContext, AppAuthenticationService authentication) =>
            {
                if (httpContext.Items[SessionCookieEvents.CurrentSessionKey] is ValidatedSession validated)
                {
                    await authentication.LogoutAsync(validated.Session.Id, httpContext.RequestAborted);
                }

                await httpContext.SignOutAsync(AuthorizationPolicies.SessionScheme);
                return Results.NoContent();
            })
            .RequireAuthorization()
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        app.MapGet("/api/auth/me", (HttpContext httpContext) =>
            {
                if (httpContext.Items[SessionCookieEvents.CurrentSessionKey] is not ValidatedSession validated)
                {
                    return Results.Unauthorized();
                }

                return Results.Ok(validated.User);
            })
            .RequireAuthorization();

        app.MapPost("/api/auth/change-password", async (
                ChangePasswordRequest request,
                HttpContext httpContext,
                AppAuthenticationService authentication) =>
            {
                if (httpContext.Items[SessionCookieEvents.CurrentSessionKey] is not ValidatedSession validated)
                {
                    return Results.Unauthorized();
                }

                var result = await authentication.ChangePasswordAsync(
                    validated.User.Id,
                    validated.Session.Id,
                    request.CurrentPassword,
                    request.NewPassword,
                    httpContext.RequestAborted);

                return result.Succeeded
                    ? Results.NoContent()
                    : Results.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: result.Error!.Message);
            })
            .RequireAuthorization()
            .AddEndpointFilter<AntiforgeryEndpointFilter>();

        return app;
    }
}
