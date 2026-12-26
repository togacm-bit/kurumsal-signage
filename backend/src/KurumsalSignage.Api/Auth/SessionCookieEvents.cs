using System.Security.Claims;
using KurumsalSignage.Application.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using AppAuthenticationService = KurumsalSignage.Application.Identity.AuthenticationService;

namespace KurumsalSignage.Api.Auth;

public sealed class SessionCookieEvents : CookieAuthenticationEvents
{
    public const string CurrentSessionKey = "identity.session";

    public const string SessionIdClaim = "sid";

    public const string ExpiredSessionErrorCode = "session_expired";

    private readonly AppAuthenticationService _authentication;

    public SessionCookieEvents(AppAuthenticationService authentication) => _authentication = authentication;

    public override async Task RedirectToLogin(RedirectContext<CookieAuthenticationOptions> context)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;

        // A presented but invalid session cookie (expired or revoked) is distinguishable from
        // "never signed in"; the client uses the code to show the Turkish session-expired state.
        // The check reads the request cookie because an expired ticket never reaches
        // ValidatePrincipal.
        if (context.Request.Cookies.ContainsKey(context.Options.Cookie.Name ?? string.Empty))
        {
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsJsonAsync(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Oturumunuz sona erdi.",
                Extensions = { ["code"] = ExpiredSessionErrorCode }
            });
        }
    }

    public override Task RedirectToAccessDenied(RedirectContext<CookieAuthenticationOptions> context)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }

    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var sessionIdValue = context.Principal?.FindFirstValue(SessionIdClaim);
        if (!Guid.TryParse(sessionIdValue, out var sessionId))
        {
            await RejectAsync(context);
            return;
        }

        var validated = await _authentication.ValidateSessionAsync(
            sessionId,
            context.HttpContext.RequestAborted);

        if (validated is null)
        {
            await RejectAsync(context);
            return;
        }

        context.HttpContext.Items[CurrentSessionKey] = validated;
    }

    private static async Task RejectAsync(CookieValidatePrincipalContext context)
    {
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(context.Scheme.Name);
    }
}
