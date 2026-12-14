using KurumsalSignage.Application.Identity.Abstractions;
using KurumsalSignage.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class UserSessionRepository : IUserSessionRepository
{
    private readonly SignageDbContext _db;

    public UserSessionRepository(SignageDbContext db) => _db = db;

    public Task AddAsync(UserSession session, CancellationToken cancellationToken) =>
        _db.UserSessions.AddAsync(session, cancellationToken).AsTask();

    public Task<UserSession?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        _db.UserSessions.FirstOrDefaultAsync(session => session.Id == id, cancellationToken);

    public async Task<IReadOnlyList<UserSession>> ListForUserAsync(
        Guid userId,
        CancellationToken cancellationToken) =>
        await _db.UserSessions
            .Where(session => session.UserId == userId)
            .ToListAsync(cancellationToken);

    public async Task RevokeAllForUserAsync(
        Guid userId,
        DateTimeOffset now,
        Guid? exceptSessionId,
        CancellationToken cancellationToken)
    {
        var sessions = await _db.UserSessions
            .Where(session => session.UserId == userId && session.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);

        foreach (var session in sessions)
        {
            if (exceptSessionId is not null && session.Id == exceptSessionId)
            {
                continue;
            }

            session.Revoke(now);
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        _db.SaveChangesAsync(cancellationToken);
}
