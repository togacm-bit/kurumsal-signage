using KurumsalSignage.Domain.Identity;

namespace KurumsalSignage.Application.Identity.Abstractions;

public interface IUserSessionRepository
{
    Task AddAsync(UserSession session, CancellationToken cancellationToken);

    Task<UserSession?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<UserSession>> ListForUserAsync(Guid userId, CancellationToken cancellationToken);

    Task RevokeAllForUserAsync(
        Guid userId,
        DateTimeOffset now,
        Guid? exceptSessionId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Replaces every active session of a staff account with the given one, under a per-user
    /// database lock so two concurrent logins cannot leave two active sessions behind.
    /// </summary>
    Task ReplaceStaffSessionAsync(
        Guid userId,
        UserSession session,
        DateTimeOffset now,
        CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
