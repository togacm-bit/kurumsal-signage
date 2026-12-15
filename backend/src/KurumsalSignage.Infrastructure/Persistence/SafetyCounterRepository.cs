using KurumsalSignage.Application.Signage.Abstractions;
using KurumsalSignage.Domain.Signage;
using Microsoft.EntityFrameworkCore;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class SafetyCounterRepository : ISafetyCounterRepository
{
    private readonly SignageDbContext _db;

    public SafetyCounterRepository(SignageDbContext db) => _db = db;

    public Task<SignageSettings?> FindSettingsAsync(CancellationToken cancellationToken) =>
        _db.SignageSettings.FirstOrDefaultAsync(settings => settings.Id == SignageSettings.SingletonId, cancellationToken);

    public void AddSettings(SignageSettings settings) => _db.SignageSettings.Add(settings);

    public Task AddAccidentAsync(AccidentRecord record, CancellationToken cancellationToken) =>
        _db.AccidentRecords.AddAsync(record, cancellationToken).AsTask();

    public async Task<IReadOnlyList<AccidentRecord>> ListAccidentsAsync(CancellationToken cancellationToken) =>
        await _db.AccidentRecords
            .OrderByDescending(record => record.Date)
            .ThenByDescending(record => record.RecordedAtUtc)
            .ToListAsync(cancellationToken);

    public async Task<DateOnly?> FindLastAccidentDateAsync(CancellationToken cancellationToken) =>
        await _db.AccidentRecords.MaxAsync(record => (DateOnly?)record.Date, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        _db.SaveChangesAsync(cancellationToken);
}
