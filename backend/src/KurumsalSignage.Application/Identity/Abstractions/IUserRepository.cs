using KurumsalSignage.Domain.Identity;

namespace KurumsalSignage.Application.Identity.Abstractions;

public interface IUserRepository
{
    Task<User?> FindByUsernameAsync(string normalizedUsername, CancellationToken cancellationToken);

    Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> UsernameExistsAsync(string normalizedUsername, CancellationToken cancellationToken);

    Task AddAsync(User user, CancellationToken cancellationToken);

    /// <summary>
    /// Records a failed login atomically in the database: increments the counter, starts the
    /// lockout at the threshold and treats an elapsed lockout as a fresh start. Two concurrent
    /// failures therefore cannot lose a count.
    /// </summary>
    Task RegisterFailedLoginAsync(
        Guid userId,
        DateTimeOffset now,
        int threshold,
        TimeSpan lockoutDuration,
        CancellationToken cancellationToken);

    Task RegisterSuccessfulLoginAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
