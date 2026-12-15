using KurumsalSignage.Domain.Identity;

namespace KurumsalSignage.Application.Identity;

public sealed record ServiceError(string Code, string Message);

public sealed record ServiceResult(bool Succeeded, ServiceError? Error)
{
    public static ServiceResult Success() => new(true, null);

    public static ServiceResult Failure(ServiceError error) => new(false, error);
}

public sealed record ServiceResult<T>(bool Succeeded, T? Value, ServiceError? Error)
{
    public static ServiceResult<T> Success(T value) => new(true, value, null);

    public static ServiceResult<T> Failure(ServiceError error) => new(false, default, error);
}

public sealed record CurrentUser(
    Guid Id,
    string Username,
    string DisplayName,
    UserRole Role,
    bool MustChangePassword);

public sealed record UserSummary(
    Guid Id,
    string Username,
    string DisplayName,
    UserRole Role,
    bool IsActive,
    bool MustChangePassword);

public sealed record UserSessionSummary(
    Guid Id,
    UserRole Role,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ExpiresAtUtc,
    bool IsActive);

public sealed record LoginResult(
    bool Succeeded,
    ServiceError? Error,
    CurrentUser? User,
    Guid? SessionId)
{
    public static LoginResult Success(CurrentUser user, Guid sessionId) => new(true, null, user, sessionId);

    public static LoginResult Failure(ServiceError error) => new(false, error, null, null);
}

public sealed record ValidatedSession(UserSession Session, CurrentUser User);

public static class IdentityErrors
{
    public static ServiceError InvalidCredentials() =>
        new("invalid_credentials", "Kullanıcı adı veya parola hatalı.");

    public static ServiceError Forbidden() =>
        new("forbidden", "Bu işlem için yetkiniz yok.");

    public static ServiceError WeakPassword() =>
        new("weak_password", "Parola en az 8 karakter olmalıdır.");

    public static ServiceError InvalidCurrentPassword() =>
        new("invalid_current_password", "Mevcut parola hatalı.");

    public static ServiceError DuplicateUsername() =>
        new("duplicate_username", "Bu kullanıcı adı zaten kullanılıyor.");

    public static ServiceError InvalidUsername() =>
        new("invalid_username", "Kullanıcı adı boş olamaz.");

    public static ServiceError UsernameTooLong() =>
        new("invalid_username", $"Kullanıcı adı en fazla {User.UsernameMaxLength} karakter olabilir.");

    public static ServiceError InvalidDisplayName() =>
        new("invalid_display_name", "Görünen ad boş olamaz.");

    public static ServiceError DisplayNameTooLong() =>
        new("invalid_display_name", $"Görünen ad en fazla {User.DisplayNameMaxLength} karakter olabilir.");

    public static ServiceError InvalidRole() =>
        new("invalid_role", "Geçersiz rol.");

    public static ServiceError UserNotFound() =>
        new("user_not_found", "Kullanıcı bulunamadı.");

    public static ServiceError SessionNotFound() =>
        new("session_not_found", "Oturum bulunamadı.");
}
