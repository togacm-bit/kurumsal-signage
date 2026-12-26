namespace KurumsalSignage.Application.Identity.Abstractions;

/// <summary>
/// Closes realtime connections that belong to sessions which were revoked.
/// </summary>
public interface ISessionConnectionRevoker
{
    void RevokeSession(Guid sessionId);

    void RevokeUserSessions(Guid userId, Guid? exceptSessionId = null);
}
