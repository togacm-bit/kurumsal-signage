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

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
