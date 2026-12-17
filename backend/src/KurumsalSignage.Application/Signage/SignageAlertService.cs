using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Signage.Abstractions;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.Application.Signage;

/// <summary>
/// Anlık uyarı yönetimi ve gösterimi (spec 0007). Yetki kapısı servis düzeyinde zorlanır:
/// yönetim işlemleri <see cref="Permission.ManageContent"/> ister (Admin, SafetySpecialist).
/// </summary>
public sealed class SignageAlertService
{
    private const int MaxWriteAttempts = 5;

    private readonly ISignageAlertRepository _repository;
    private readonly ISignageAlertNotifier _notifier;
    private readonly TimeProvider _clock;

    public SignageAlertService(
        ISignageAlertRepository repository,
        ISignageAlertNotifier notifier,
        TimeProvider clock)
    {
        _repository = repository;
        _notifier = notifier;
        _clock = clock;
    }

    public async Task<ServiceResult<SignageActiveAlertResponse>> GetActiveAsync(
        UserRole actorRole,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageContent))
        {
            return ServiceResult<SignageActiveAlertResponse>.Failure(SignageErrors.Forbidden());
        }

        var alert = await _repository.FindAsync(cancellationToken);
        var now = _clock.GetUtcNow();
        var view = alert is not null && alert.IsActive(now) ? ToView(alert, now) : null;
        return ServiceResult<SignageActiveAlertResponse>.Success(new SignageActiveAlertResponse(view));
    }

    public async Task<ServiceResult<SignageAlertView>> SendAsync(
        UserRole actorRole,
        SignageAlertInput input,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageContent))
        {
            return ServiceResult<SignageAlertView>.Failure(SignageErrors.Forbidden());
        }

        if (input.Level is null || !Enum.IsDefined(input.Level.Value))
        {
            return ServiceResult<SignageAlertView>.Failure(SignageErrors.InvalidAlertLevel());
        }

        var title = (input.Title ?? string.Empty).Trim();
        if (title.Length == 0)
        {
            return ServiceResult<SignageAlertView>.Failure(SignageErrors.AlertTitleRequired());
        }

        if (title.Length > SignageAlert.TitleMaxLength)
        {
            return ServiceResult<SignageAlertView>.Failure(SignageErrors.AlertTitleTooLong());
        }

        var message = (input.Message ?? string.Empty).Trim();
        if (message.Length == 0)
        {
            return ServiceResult<SignageAlertView>.Failure(SignageErrors.AlertMessageRequired());
        }

        if (message.Length > SignageAlert.MessageMaxLength)
        {
            return ServiceResult<SignageAlertView>.Failure(SignageErrors.AlertMessageTooLong());
        }

        var duration = input.DurationSeconds ?? SignageAlert.DefaultDurationSeconds;
        if (duration is < SignageAlert.MinDurationSeconds or > SignageAlert.MaxDurationSeconds)
        {
            return ServiceResult<SignageAlertView>.Failure(SignageErrors.InvalidAlertDuration());
        }

        var now = _clock.GetUtcNow();
        for (var attempt = 1; attempt <= MaxWriteAttempts; attempt++)
        {
            try
            {
                var alert = await _repository.FindAsync(cancellationToken);
                if (alert is null)
                {
                    alert = SignageAlert.SendNew(input.Level.Value, title, message, duration, now);
                    _repository.Add(alert);
                }
                else
                {
                    alert.Send(input.Level.Value, title, message, duration, now);
                }

                await _repository.SaveChangesAsync(cancellationToken);
                await _notifier.PublishAsync(ToScreenAlert(alert, now), cancellationToken);
                return ServiceResult<SignageAlertView>.Success(ToView(alert, now));
            }
            catch (SignageConflictException)
            {
                if (attempt == MaxWriteAttempts)
                {
                    return ServiceResult<SignageAlertView>.Failure(SignageErrors.OperationConflict());
                }
            }
        }

        return ServiceResult<SignageAlertView>.Failure(SignageErrors.OperationConflict());
    }

    public async Task<ServiceResult> CancelAsync(UserRole actorRole, CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageContent))
        {
            return ServiceResult.Failure(SignageErrors.Forbidden());
        }

        var alert = await _repository.FindAsync(cancellationToken);
        var now = _clock.GetUtcNow();
        if (alert is null || !alert.IsActive(now))
        {
            return ServiceResult.Failure(SignageErrors.AlertNotFound());
        }

        _repository.Remove(alert);
        await _repository.SaveChangesAsync(cancellationToken);
        await _notifier.PublishAsync(null, cancellationToken);
        return ServiceResult.Success();
    }

    /// <summary>Ekran payload'u için aktif uyarı; çağıran ekran yetkisini zaten doğrulamıştır.</summary>
    public async Task<SignageScreenAlert?> GetScreenAlertAsync(CancellationToken cancellationToken)
    {
        var alert = await _repository.FindAsync(cancellationToken);
        var now = _clock.GetUtcNow();
        return alert is not null && alert.IsActive(now) ? ToScreenAlert(alert, now) : null;
    }

    private static SignageAlertView ToView(SignageAlert alert, DateTimeOffset now) =>
        new(
            alert.Level,
            alert.Title,
            alert.Message,
            alert.SentAtUtc,
            alert.ExpiresAtUtc,
            alert.RemainingSeconds(now));

    private static SignageScreenAlert ToScreenAlert(SignageAlert alert, DateTimeOffset now) =>
        new(
            alert.Level,
            alert.Title,
            alert.Message,
            alert.SentAtUtc,
            alert.ExpiresAtUtc,
            alert.RemainingSeconds(now));
}
