using KurumsalSignage.Application.Identity.Abstractions;
using KurumsalSignage.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class UserRepository : IUserRepository
{
    private readonly SignageDbContext _db;

    public UserRepository(SignageDbContext db) => _db = db;

    public Task<User?> FindByUsernameAsync(string normalizedUsername, CancellationToken cancellationToken) =>
        _db.Users.FirstOrDefaultAsync(user => user.Username == normalizedUsername, cancellationToken);

    public Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        _db.Users.FirstOrDefaultAsync(user => user.Id == id, cancellationToken);

    public Task<bool> UsernameExistsAsync(string normalizedUsername, CancellationToken cancellationToken) =>
        _db.Users.AnyAsync(user => user.Username == normalizedUsername, cancellationToken);

    public Task AddAsync(User user, CancellationToken cancellationToken) =>
        _db.Users.AddAsync(user, cancellationToken).AsTask();

    public Task RegisterFailedLoginAsync(
        Guid userId,
        DateTimeOffset now,
        int threshold,
        TimeSpan lockoutDuration,
        CancellationToken cancellationToken) =>
        _db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE users
            SET access_failed_count = CASE
                    WHEN lockout_end_utc IS NOT NULL AND lockout_end_utc <= {now} THEN 1
                    ELSE access_failed_count + 1
                END,
                lockout_end_utc = CASE
                    WHEN (CASE
                            WHEN lockout_end_utc IS NOT NULL AND lockout_end_utc <= {now} THEN 1
                            ELSE access_failed_count + 1
                          END) >= {threshold}
                    THEN {now + lockoutDuration}
                    ELSE NULL
                END
            WHERE id = {userId}
            """, cancellationToken);

    public Task RegisterSuccessfulLoginAsync(Guid userId, CancellationToken cancellationToken) =>
        _db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE users
            SET access_failed_count = 0, lockout_end_utc = NULL
            WHERE id = {userId}
            """, cancellationToken);

    public async Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken) =>
        await _db.Users.ToListAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        _db.SaveChangesAsync(cancellationToken);
}
