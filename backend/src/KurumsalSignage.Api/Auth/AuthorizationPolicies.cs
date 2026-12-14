using KurumsalSignage.Domain.Identity;
using Microsoft.AspNetCore.Authorization;

namespace KurumsalSignage.Api.Auth;

public static class AuthorizationPolicies
{
    public const string SessionScheme = "Session";
    public const string UsersManage = "Users.Manage";
    public const string Staff = "Staff";

    public static void Configure(AuthorizationOptions options)
    {
        options.FallbackPolicy = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .Build();

        options.AddPolicy(UsersManage, policy =>
            policy.RequireRole(nameof(UserRole.Admin)));

        options.AddPolicy(Staff, policy =>
            policy.RequireRole(nameof(UserRole.Admin), nameof(UserRole.SafetySpecialist)));
    }
}
