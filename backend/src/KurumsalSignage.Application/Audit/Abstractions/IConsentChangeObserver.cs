using KurumsalSignage.Domain.Identity;

namespace KurumsalSignage.Application.Audit.Abstractions;

/// <summary>
/// Rıza olayı ile aynı işlemde çalışan gözlemci (spec 0035): <see cref="PrepareChangeAsync"/>
/// SaveChanges öncesi aynı DbContext'e outbox satırı ekler; <see cref="OnCommittedAsync"/> commit
/// sonrası en iyi çaba temizlik/bildirim dener.
/// </summary>
public interface IConsentChangeObserver
{
    Task PrepareChangeAsync(
        Guid userId,
        UserRole role,
        string consentType,
        bool granted,
        CancellationToken cancellationToken);

    Task OnCommittedAsync(
        Guid userId,
        UserRole role,
        string consentType,
        bool granted,
        CancellationToken cancellationToken);
}
