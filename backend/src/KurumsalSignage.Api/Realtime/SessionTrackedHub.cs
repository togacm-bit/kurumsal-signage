using Microsoft.AspNetCore.SignalR;

namespace KurumsalSignage.Api.Realtime;

/// <summary>
/// Açık bağlantıyı oturum iptaliyle kapatılabilmesi için kaydeden hub tabanı (spec 0029).
/// </summary>
public abstract class SessionTrackedHub : Hub
{
    private readonly IHubConnectionRegistry _connections;

    protected SessionTrackedHub(IHubConnectionRegistry connections) => _connections = connections;

    public override async Task OnConnectedAsync()
    {
        _connections.Track(Context);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        _connections.Untrack(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }
}
