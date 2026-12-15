using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Identity.Abstractions;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace KurumsalSignage.Infrastructure.Identity;

public sealed class IdentitySeeder
{
    private readonly SignageDbContext _db;
    private readonly IPasswordHasher _hasher;
    private readonly TimeProvider _clock;

    public IdentitySeeder(SignageDbContext db, IPasswordHasher hasher, TimeProvider clock)
    {
        _db = db;
        _hasher = hasher;
        _clock = clock;
    }

    public async Task SeedAsync(
        string username,
        string displayName,
        string initialPassword,
        CancellationToken cancellationToken)
    {
        var hasAdmin = await _db.Users.AnyAsync(user => user.Role == UserRole.Admin, cancellationToken);
        if (hasAdmin)
        {
            return;
        }

        var admin = User.Create(
            Guid.CreateVersion7(),
            SessionPolicy.NormalizeUsername(username),
            displayName.Trim(),
            _hasher.Hash(initialPassword),
            UserRole.Admin,
            mustChangePassword: true,
            _clock.GetUtcNow());

        await _db.Users.AddAsync(admin, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
    }
}
