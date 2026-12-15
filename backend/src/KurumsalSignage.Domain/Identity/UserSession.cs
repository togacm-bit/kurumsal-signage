namespace KurumsalSignage.Domain.Identity;

public sealed class UserSession
{
    private UserSession()
    {
    }

    private UserSession(Guid id, Guid userId, UserRole role, DateTimeOffset createdAtUtc, DateTimeOffset? expiresAtUtc)
    {
        Id = id;
        UserId = userId;
        Role = role;
        CreatedAtUtc = createdAtUtc;
        ExpiresAtUtc = expiresAtUtc;
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public UserRole Role { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? ExpiresAtUtc { get; private set; }

    public DateTimeOffset? RevokedAtUtc { get; private set; }

    public static UserSession Create(
        Guid id,
        Guid userId,
        UserRole role,
        DateTimeOffset createdAtUtc,
        DateTimeOffset? expiresAtUtc) =>
        new(id, userId, role, createdAtUtc, expiresAtUtc);

    public bool IsActive(DateTimeOffset now) =>
        RevokedAtUtc is null && (ExpiresAtUtc is null || ExpiresAtUtc > now);

    public void Revoke(DateTimeOffset now) => RevokedAtUtc = now;
}
