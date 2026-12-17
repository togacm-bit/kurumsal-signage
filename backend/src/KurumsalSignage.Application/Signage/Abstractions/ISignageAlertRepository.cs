using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.Application.Signage.Abstractions;

public interface ISignageAlertRepository
{
    Task<SignageAlert?> FindAsync(CancellationToken cancellationToken);

    void Add(SignageAlert alert);

    void Remove(SignageAlert alert);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
