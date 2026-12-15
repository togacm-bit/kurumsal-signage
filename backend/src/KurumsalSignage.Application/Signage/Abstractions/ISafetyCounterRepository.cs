using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.Application.Signage.Abstractions;

public interface ISafetyCounterRepository
{
    Task<SignageSettings?> FindSettingsAsync(CancellationToken cancellationToken);

    Task AddAccidentAsync(AccidentRecord record, CancellationToken cancellationToken);

    Task<IReadOnlyList<AccidentRecord>> ListAccidentsAsync(CancellationToken cancellationToken);

    Task<DateOnly?> FindLastAccidentDateAsync(CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
