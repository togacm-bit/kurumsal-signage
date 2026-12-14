namespace KurumsalSignage.Domain.Identity;

public sealed class User
{
    public const int UsernameMaxLength = 64;
    public const int DisplayNameMaxLength = 128;

    private User()
    {
    }

    private User(
        Guid id,
        string username,
        string displayName,
        string passwordHash,
        UserRole role,
        bool mustChangePassword,
        DateTimeOffset createdAtUtc)
    {
        Id = id;
        Username = username;
        DisplayName = displayName;
        PasswordHash = passwordHash;
        Role = role;
        IsActive = true;
        MustChangePassword = mustChangePassword;
        CreatedAtUtc = createdAtUtc;
    }

    public Guid Id { get; private set; }

    public string Username { get; private set; } = string.Empty;

    public string DisplayName { get; private set; } = string.Empty;

    public string PasswordHash { get; private set; } = string.Empty;

    public UserRole Role { get; private set; }

    public bool IsActive { get; private set; }

    public bool MustChangePassword { get; private set; }

    public int AccessFailedCount { get; private set; }

    public DateTimeOffset? LockoutEndUtc { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static User Create(
        Guid id,
        string username,
        string displayName,
        string passwordHash,
        UserRole role,
        bool mustChangePassword,
        DateTimeOffset createdAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);

        return new User(id, username, displayName, passwordHash, role, mustChangePassword, createdAtUtc);
    }

    public bool IsLockedOut(DateTimeOffset now) => LockoutEndUtc is not null && LockoutEndUtc > now;

    public void ClearExpiredLockout(DateTimeOffset now)
    {
        if (LockoutEndUtc is null || LockoutEndUtc > now)
        {
            return;
        }

        LockoutEndUtc = null;
        AccessFailedCount = 0;
    }

    public void RegisterFailedLogin(DateTimeOffset now, int threshold, TimeSpan lockoutFor)
    {
        AccessFailedCount++;
        LockoutEndUtc = AccessFailedCount >= threshold ? now + lockoutFor : null;
    }

    public void RegisterSuccessfulLogin()
    {
        AccessFailedCount = 0;
        LockoutEndUtc = null;
    }

    public void ChangePassword(string passwordHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        PasswordHash = passwordHash;
        MustChangePassword = false;
    }

    public void ResetPassword(string passwordHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        PasswordHash = passwordHash;
        MustChangePassword = true;
    }

    public void ChangeRole(UserRole role) => Role = role;

    public void Deactivate() => IsActive = false;
}
