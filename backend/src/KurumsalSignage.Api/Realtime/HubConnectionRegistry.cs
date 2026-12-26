using System.Collections.Concurrent;
using System.Security.Claims;
using KurumsalSignage.Api.Auth;
using KurumsalSignage.Application.Identity.Abstractions;
using Microsoft.AspNetCore.SignalR;

namespace KurumsalSignage.Api.Realtime;

/// <summary>
/// Açık SignalR bağlantılarını kullanıcı ve oturum kimliğiyle izler; iptal edilen oturumlara ait
/// bağlantıları kapatır (spec 0029). Tüm hub'lar aynı kaydı paylaşır.
/// </summary>
public sealed class HubConnectionRegistry : IHubConnectionRegistry, ISessionConnectionRevoker
{
    private readonly ConcurrentDictionary<string, TrackedConnection> _connections =
        new(StringComparer.Ordinal);

    public void Track(HubCallerContext context)
    {
        var user = context.User;
        var userId = ParseGuid(user?.FindFirstValue(ClaimTypes.NameIdentifier));
        var sessionId = ParseGuid(user?.FindFirstValue(SessionCookieEvents.SessionIdClaim));
        _connections[context.ConnectionId] = new TrackedConnection(context, userId, sessionId);
    }

    public void Untrack(string connectionId)
    {
        _connections.TryRemove(connectionId, out _);
    }

    public void RevokeSession(Guid sessionId)
    {
        foreach (var pair in _connections.ToArray())
        {
            if (pair.Value.SessionId == sessionId)
            {
                Abort(pair.Key, pair.Value);
            }
        }
    }

    public void RevokeUserSessions(Guid userId, Guid? exceptSessionId = null)
    {
        foreach (var pair in _connections.ToArray())
        {
            if (pair.Value.UserId == userId
                && (exceptSessionId is null || pair.Value.SessionId != exceptSessionId))
            {
                Abort(pair.Key, pair.Value);
            }
        }
    }

    private void Abort(string connectionId, TrackedConnection connection)
    {
        _connections.TryRemove(connectionId, out _);
        try
        {
            connection.Context.Abort();
        }
        catch (Exception)
        {
            // Bağlantı zaten kapanmış olabilir; diğer iptaller devam eder.
        }
    }

    private static Guid? ParseGuid(string? value) =>
        Guid.TryParse(value, out var parsed) ? parsed : null;

    private sealed record TrackedConnection(HubCallerContext Context, Guid? UserId, Guid? SessionId);
}
