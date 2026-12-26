using KurumsalSignage.Application.Identity.Abstractions;
using KurumsalSignage.Domain.Identity;

namespace KurumsalSignage.Application.Identity;

public sealed class AuthenticationService
{
    public const int LockoutThreshold = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);
    public const string GenericLoginError = "Kullanıcı adı veya parola hatalı.";

    private readonly IUserRepository _users;
    private readonly IUserSessionRepository _sessions;
    private readonly IPasswordHasher _hasher;
    private readonly TimeProvider _clock;
    private readonly ISessionConnectionRevoker _connectionRevoker;

    public AuthenticationService(
        IUserRepository users,
        IUserSessionRepository sessions,
        IPasswordHasher hasher,
        TimeProvider clock,
        ISessionConnectionRevoker connectionRevoker)
    {
        _users = users;
        _sessions = sessions;
        _hasher = hasher;
        _clock = clock;
        _connectionRevoker = connectionRevoker;
    }

    public async Task<LoginResult> LoginAsync(
        string username,
        string password,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
        {
            return LoginResult.Failure(IdentityErrors.InvalidCredentials());
        }

        var normalizedUsername = SessionPolicy.NormalizeUsername(username);
        var user = await _users.FindByUsernameAsync(normalizedUsername, cancellationToken);
        if (user is null || !user.IsActive)
        {
            _hasher.VerifyDummy(password);
            return LoginResult.Failure(IdentityErrors.InvalidCredentials());
        }

        var now = _clock.GetUtcNow();
        if (user.IsLockedOut(now))
        {
            _hasher.VerifyDummy(password);
            return LoginResult.Failure(IdentityErrors.InvalidCredentials());
        }

        if (!_hasher.Verify(password, user.PasswordHash))
        {
            await _users.RegisterFailedLoginAsync(
                user.Id,
                now,
                LockoutThreshold,
                LockoutDuration,
                cancellationToken);
            return LoginResult.Failure(IdentityErrors.InvalidCredentials());
        }

        await _users.RegisterSuccessfulLoginAsync(user.Id, cancellationToken);

        var session = UserSession.Create(
            Guid.CreateVersion7(),
            user.Id,
            user.Role,
            now,
            SessionPolicy.ExpiresAt(user.Role, now));

        if (SessionPolicy.IsStaff(user.Role))
        {
            await _sessions.ReplaceStaffSessionAsync(user.Id, session, now, cancellationToken);
            _connectionRevoker.RevokeUserSessions(user.Id, exceptSessionId: session.Id);
        }
        else
        {
            await _sessions.AddAsync(session, cancellationToken);
            await _users.SaveChangesAsync(cancellationToken);
        }

        return LoginResult.Success(ToCurrentUser(user), session.Id);
    }

    public async Task<ValidatedSession?> ValidateSessionAsync(
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        var session = await _sessions.FindAsync(sessionId, cancellationToken);
        if (session is null || !session.IsActive(_clock.GetUtcNow()))
        {
            return null;
        }

        var user = await _users.FindByIdAsync(session.UserId, cancellationToken);
        if (user is null || !user.IsActive || user.Role != session.Role)
        {
            return null;
        }

        return new ValidatedSession(session, ToCurrentUser(user));
    }

    public async Task LogoutAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var session = await _sessions.FindAsync(sessionId, cancellationToken);
        if (session is null)
        {
            return;
        }

        session.Revoke(_clock.GetUtcNow());
        await _sessions.SaveChangesAsync(cancellationToken);
        _connectionRevoker.RevokeSession(session.Id);
    }

    public async Task<ServiceResult> ChangePasswordAsync(
        Guid userId,
        Guid currentSessionId,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken)
    {
        if (!PasswordPolicy.IsValid(newPassword))
        {
            return ServiceResult.Failure(IdentityErrors.WeakPassword());
        }

        var user = await _users.FindByIdAsync(userId, cancellationToken);
        if (user is null || !user.IsActive)
        {
            return ServiceResult.Failure(IdentityErrors.Forbidden());
        }

        if (string.IsNullOrEmpty(currentPassword)
            || !_hasher.Verify(currentPassword, user.PasswordHash))
        {
            return ServiceResult.Failure(IdentityErrors.InvalidCurrentPassword());
        }

        var now = _clock.GetUtcNow();
        user.ChangePassword(_hasher.Hash(newPassword));
        await _sessions.RevokeAllForUserAsync(user.Id, now, currentSessionId, cancellationToken);
        await _users.SaveChangesAsync(cancellationToken);
        _connectionRevoker.RevokeUserSessions(user.Id, exceptSessionId: currentSessionId);

        return ServiceResult.Success();
    }

    private static CurrentUser ToCurrentUser(User user) =>
        new(user.Id, user.Username, user.DisplayName, user.Role, user.MustChangePassword);
}
