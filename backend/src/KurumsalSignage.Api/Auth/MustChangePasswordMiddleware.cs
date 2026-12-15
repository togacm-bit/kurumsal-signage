using KurumsalSignage.Application.Identity;
using Microsoft.AspNetCore.Mvc;

namespace KurumsalSignage.Api.Auth;

public sealed class MustChangePasswordMiddleware
{
    private static readonly HashSet<string> AllowedPaths = new(StringComparer.OrdinalIgnoreCase)
    {
        "/api/health",
        "/api/auth/login",
        "/api/auth/logout",
        "/api/auth/me",
        "/api/auth/change-password",
        "/api/auth/antiforgery"
    };

    private readonly RequestDelegate _next;

    public MustChangePasswordMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated == true
            && context.Items[SessionCookieEvents.CurrentSessionKey] is ValidatedSession { User.MustChangePassword: true }
            && !AllowedPaths.Contains(context.Request.Path.Value ?? string.Empty))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsJsonAsync(new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Parola değiştirilmeden bu işlem yapılamaz.",
                Extensions = { ["code"] = "password_change_required" }
            });
            return;
        }

        await _next(context);
    }
}
