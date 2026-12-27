using System.Security.Claims;
using KurumsalSignage.Api.Auth;
using Microsoft.AspNetCore.SignalR;
using AppAuthenticationService = KurumsalSignage.Application.Identity.AuthenticationService;

namespace KurumsalSignage.Api.Realtime;

/// <summary>
/// Açık bağlantıyı oturum iptaliyle kapatılabilmesi için kaydeden hub tabanı (spec 0029).
/// Kayıttan hemen sonra oturumun güncel geçerliliğini yeniden doğrular; çerez doğrulaması ile
/// kayıt arasında commit edilen bir iptal/rol değişikliği bağlantının açık kalmasına yol açmaz
/// (spec 0031).
/// </summary>
public abstract class SessionTrackedHub : Hub
{
    private readonly IHubConnectionRegistry _connections;
    private readonly AppAuthenticationService _authentication;

    protected SessionTrackedHub(IHubConnectionRegistry connections, AppAuthenticationService authentication)
    {
        _connections = connections;
        _authentication = authentication;
    }

    public override async Task OnConnectedAsync()
    {
        if (!await RegisterConnectionAsync())
        {
            return;
        }

        await OnSessionConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        _connections.Untrack(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }

    /// <summary>
    /// Bağlantıyı kaydeder ve oturumu güncel duruma göre yeniden doğrular. Geçersizse bağlantıyı
    /// kayıttan çıkarıp kapatır ve <c>false</c> döner; grup eklemeleri bu durumda hiç çalışmaz.
    /// </summary>
    protected async Task<bool> RegisterConnectionAsync()
    {
        _connections.Track(Context);

        var sessionIdValue = Context.User?.FindFirstValue(SessionCookieEvents.SessionIdClaim);
        if (!Guid.TryParse(sessionIdValue, out var sessionId))
        {
            return Reject(Context.ConnectionId);
        }

        try
        {
            var validated = await _authentication.ValidateSessionAsync(sessionId, Context.ConnectionAborted);
            return validated is not null || Reject(Context.ConnectionId);
        }
        catch (OperationCanceledException)
        {
            return Reject(Context.ConnectionId);
        }
    }

    /// <summary>Doğrulama geçtikten sonra grup üyeliği kuran hub'lar için kanca.</summary>
    protected virtual Task OnSessionConnectedAsync() => base.OnConnectedAsync();

    private bool Reject(string connectionId)
    {
        _connections.Untrack(connectionId);
        try
        {
            Context.Abort();
        }
        catch (Exception)
        {
            // Bağlantı eşzamanlı iptal akışı tarafından zaten kapatılmış olabilir.
        }

        return false;
    }
}
