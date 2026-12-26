using KurumsalSignage.Application.Identity.Abstractions;
using KurumsalSignage.Domain.Identity;

namespace KurumsalSignage.Application.Identity;

public sealed class UserManagementService
{
    private readonly IUserRepository _users;
    private readonly IUserSessionRepository _sessions;
    private readonly IPasswordHasher _hasher;
    private readonly TimeProvider _clock;
    private readonly ISessionConnectionRevoker _connectionRevoker;

    public UserManagementService(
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

    public async Task<ServiceResult<IReadOnlyList<UserSummary>>> ListAsync(
        UserRole actorRole,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageUsers))
        {
            return ServiceResult<IReadOnlyList<UserSummary>>.Failure(IdentityErrors.Forbidden());
        }

        var users = await _users.ListAsync(cancellationToken);
        var summaries = users
            .OrderBy(user => user.Username, StringComparer.Ordinal)
            .Select(ToSummary)
            .ToList();

        return ServiceResult<IReadOnlyList<UserSummary>>.Success(summaries);
    }

    public async Task<ServiceResult<UserSummary>> CreateAsync(
        UserRole actorRole,
        string username,
        string displayName,
        UserRole role,
        string temporaryPassword,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageUsers))
        {
            return ServiceResult<UserSummary>.Failure(IdentityErrors.Forbidden());
        }

        if (string.IsNullOrWhiteSpace(username))
        {
            return ServiceResult<UserSummary>.Failure(IdentityErrors.InvalidUsername());
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            return ServiceResult<UserSummary>.Failure(IdentityErrors.InvalidDisplayName());
        }

        var normalizedUsername = SessionPolicy.NormalizeUsername(username);
        if (normalizedUsername.Length > User.UsernameMaxLength)
        {
            return ServiceResult<UserSummary>.Failure(IdentityErrors.UsernameTooLong());
        }

        var trimmedDisplayName = displayName.Trim();
        if (trimmedDisplayName.Length > User.DisplayNameMaxLength)
        {
            return ServiceResult<UserSummary>.Failure(IdentityErrors.DisplayNameTooLong());
        }

        if (!Enum.IsDefined(role))
        {
            return ServiceResult<UserSummary>.Failure(IdentityErrors.InvalidRole());
        }

        if (!PasswordPolicy.IsValid(temporaryPassword))
        {
            return ServiceResult<UserSummary>.Failure(IdentityErrors.WeakPassword());
        }

        if (await _users.UsernameExistsAsync(normalizedUsername, cancellationToken))
        {
            return ServiceResult<UserSummary>.Failure(IdentityErrors.DuplicateUsername());
        }

        var now = _clock.GetUtcNow();
        var user = User.Create(
            Guid.CreateVersion7(),
            normalizedUsername,
            trimmedDisplayName,
            _hasher.Hash(temporaryPassword),
            role,
            mustChangePassword: true,
            now);

        await _users.AddAsync(user, cancellationToken);
        await _users.SaveChangesAsync(cancellationToken);

        return ServiceResult<UserSummary>.Success(ToSummary(user));
    }

    public async Task<ServiceResult<UserSummary>> ChangeRoleAsync(
        UserRole actorRole,
        Guid userId,
        UserRole role,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageUsers))
        {
            return ServiceResult<UserSummary>.Failure(IdentityErrors.Forbidden());
        }

        if (!Enum.IsDefined(role))
        {
            return ServiceResult<UserSummary>.Failure(IdentityErrors.InvalidRole());
        }

        var user = await _users.FindByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return ServiceResult<UserSummary>.Failure(IdentityErrors.UserNotFound());
        }

        user.ChangeRole(role);
        await _sessions.RevokeAllForUserAsync(user.Id, _clock.GetUtcNow(), exceptSessionId: null, cancellationToken);
        await _users.SaveChangesAsync(cancellationToken);
        _connectionRevoker.RevokeUserSessions(user.Id);

        return ServiceResult<UserSummary>.Success(ToSummary(user));
    }

    public async Task<ServiceResult> ResetPasswordAsync(
        UserRole actorRole,
        Guid userId,
        string temporaryPassword,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageUsers))
        {
            return ServiceResult.Failure(IdentityErrors.Forbidden());
        }

        if (!PasswordPolicy.IsValid(temporaryPassword))
        {
            return ServiceResult.Failure(IdentityErrors.WeakPassword());
        }

        var user = await _users.FindByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return ServiceResult.Failure(IdentityErrors.UserNotFound());
        }

        user.ResetPassword(_hasher.Hash(temporaryPassword));
        await _sessions.RevokeAllForUserAsync(user.Id, _clock.GetUtcNow(), exceptSessionId: null, cancellationToken);
        await _users.SaveChangesAsync(cancellationToken);
        _connectionRevoker.RevokeUserSessions(user.Id);

        return ServiceResult.Success();
    }

    public async Task<ServiceResult> DeactivateAsync(
        UserRole actorRole,
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageUsers))
        {
            return ServiceResult.Failure(IdentityErrors.Forbidden());
        }

        var user = await _users.FindByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return ServiceResult.Failure(IdentityErrors.UserNotFound());
        }

        user.Deactivate();
        await _sessions.RevokeAllForUserAsync(user.Id, _clock.GetUtcNow(), exceptSessionId: null, cancellationToken);
        await _users.SaveChangesAsync(cancellationToken);
        _connectionRevoker.RevokeUserSessions(user.Id);

        return ServiceResult.Success();
    }

    public async Task<ServiceResult<IReadOnlyList<UserSessionSummary>>> ListSessionsAsync(
        UserRole actorRole,
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageUsers))
        {
            return ServiceResult<IReadOnlyList<UserSessionSummary>>.Failure(IdentityErrors.Forbidden());
        }

        var now = _clock.GetUtcNow();
        var sessions = await _sessions.ListForUserAsync(userId, cancellationToken);
        var summaries = sessions
            .OrderByDescending(session => session.CreatedAtUtc)
            .Select(session => new UserSessionSummary(
                session.Id,
                session.Role,
                session.CreatedAtUtc,
                session.ExpiresAtUtc,
                session.IsActive(now)))
            .ToList();

        return ServiceResult<IReadOnlyList<UserSessionSummary>>.Success(summaries);
    }

    public async Task<ServiceResult> RevokeSessionAsync(
        UserRole actorRole,
        Guid userId,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageUsers))
        {
            return ServiceResult.Failure(IdentityErrors.Forbidden());
        }

        var session = await _sessions.FindAsync(sessionId, cancellationToken);
        if (session is null || session.UserId != userId)
        {
            return ServiceResult.Failure(IdentityErrors.SessionNotFound());
        }

        session.Revoke(_clock.GetUtcNow());
        await _sessions.SaveChangesAsync(cancellationToken);
        _connectionRevoker.RevokeSession(session.Id);

        return ServiceResult.Success();
    }

    private static UserSummary ToSummary(User user) =>
        new(user.Id, user.Username, user.DisplayName, user.Role, user.IsActive, user.MustChangePassword);
}
