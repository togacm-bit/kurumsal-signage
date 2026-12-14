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

    public async Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken) =>
        await _db.Users.ToListAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        _db.SaveChangesAsync(cancellationToken);
}
