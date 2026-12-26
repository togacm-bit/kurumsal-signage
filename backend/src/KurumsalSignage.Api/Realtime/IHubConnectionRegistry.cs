using Microsoft.AspNetCore.SignalR;

namespace KurumsalSignage.Api.Realtime;

public interface IHubConnectionRegistry
{
    void Track(HubCallerContext context);

    void Untrack(string connectionId);
}
