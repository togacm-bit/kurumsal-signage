using System.Security.Claims;
using KurumsalSignage.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using AppAuthenticationService = KurumsalSignage.Application.Identity.AuthenticationService;

namespace KurumsalSignage.Api.Realtime;

/// <summary>
/// Canlı sınav yayını için SignalR hub'ı (spec 0011 R-2, R-4, R-7). İstemciye açık sunucu
/// metodu yoktur; yetki kararları REST uçlarında verilir. Eğitmen bağlantıları "quiz-trainers"
/// grubuna, her kimlikli bağlantı kendi "quiz-user-{userId}" grubuna eklenir.
/// </summary>
[Authorize]
public sealed class QuizLiveHub(IHubConnectionRegistry connections, AppAuthenticationService authentication)
    : SessionTrackedHub(connections, authentication)
{
    public const string TrainerGroup = "quiz-trainers";

    public static string UserGroup(Guid userId) => $"quiz-user-{userId}";

    protected override async Task OnSessionConnectedAsync()
    {
        var roleValue = Context.User?.FindFirstValue(ClaimTypes.Role);
        if (Enum.TryParse<UserRole>(roleValue, out var role)
            && RolePermissions.Has(role, Permission.ManageQuiz))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, TrainerGroup);
        }

        var userIdValue = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(userIdValue, out var userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(userId));
        }

        await base.OnSessionConnectedAsync();
    }
}
