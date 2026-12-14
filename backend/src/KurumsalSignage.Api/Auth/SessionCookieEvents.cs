using System.Security.Claims;
using KurumsalSignage.Application.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using AppAuthenticationService = KurumsalSignage.Application.Identity.AuthenticationService;

namespace KurumsalSignage.Api.Auth;

public sealed class SessionCookieEvents : CookieAuthenticationEvents
{
    public const string CurrentSessionKey = "identity.session";

    private readonly AppAuthenticationService _authentication;

    public SessionCookieEvents(AppAuthenticationService authentication) => _authentication = authentication;

    public override Task RedirectToLogin(RedirectContext<CookieAuthenticationOptions> context)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    }

    public override Task RedirectToAccessDenied(RedirectContext<CookieAuthenticationOptions> context)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }

    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var sessionIdValue = context.Principal?.FindFirstValue("sid");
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
