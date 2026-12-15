using KurumsalSignage.Domain.Identity;

namespace KurumsalSignage.Application.Identity;

public static class SessionPolicy
{
    public static readonly TimeSpan StaffLifetime = TimeSpan.FromHours(8);
    public static readonly TimeSpan ParticipantLifetime = TimeSpan.FromHours(8);

    public static bool IsStaff(UserRole role) => role is UserRole.Admin or UserRole.SafetySpecialist;

    public static DateTimeOffset? ExpiresAt(UserRole role, DateTimeOffset now) => role switch
    {
        UserRole.Admin or UserRole.SafetySpecialist => now + StaffLifetime,
        UserRole.Participant => now + ParticipantLifetime,
        UserRole.Viewer => null,
        _ => now + StaffLifetime
    };

    public static string NormalizeUsername(string username) => username.Trim().ToLowerInvariant();
}
