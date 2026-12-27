using System.Security.Claims;
using KurumsalSignage.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using AppAuthenticationService = KurumsalSignage.Application.Identity.AuthenticationService;

namespace KurumsalSignage.Api.Realtime;

/// <summary>
/// Canlı eğitim yayını için SignalR hub'ı (spec 0009 R-2, R-4, R-7). İstemciye açık sunucu
/// metodu yoktur. Oturum olayı tüm kimlikli bağlantılara gider; katılımcı listesi olayı yalnız
/// bağlanırken rolü Admin/SafetySpecialist olan bağlantıların eklendiği "training-trainers"
/// grubuna yayınlanır.
/// </summary>
[Authorize]
public sealed class TrainingHub(IHubConnectionRegistry connections, AppAuthenticationService authentication)
    : SessionTrackedHub(connections, authentication)
{
    public const string TrainerGroup = "training-trainers";

    protected override async Task OnSessionConnectedAsync()
    {
        var roleValue = Context.User?.FindFirstValue(ClaimTypes.Role);
        if (Enum.TryParse<UserRole>(roleValue, out var role)
            && RolePermissions.Has(role, Permission.ManageTraining))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, TrainerGroup);
        }

        await base.OnSessionConnectedAsync();
    }
}
