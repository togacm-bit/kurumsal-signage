using KurumsalSignage.Application.Audit.Abstractions;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Domain.Audit;
using Microsoft.EntityFrameworkCore;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class ConsentLogRepository : IConsentLogRepository
{
    private readonly SignageDbContext _db;

    public ConsentLogRepository(SignageDbContext db) => _db = db;

    public async Task AppendAsync(ConsentLogEntry entry, CancellationToken cancellationToken)
    {
        _db.ConsentLogEntries.Add(entry);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (PostgresConflict.IsConflict(exception))
        {
            _db.ChangeTracker.Clear();
            throw new SignageConflictException("Rıza kaydı çakıştı.", exception);
        }
    }

    public async Task<IReadOnlyList<ConsentLogEntry>> ListAsync(
        Guid? userId,
        CancellationToken cancellationToken)
    {
        var query = _db.ConsentLogEntries.AsNoTracking();
        if (userId is { } id)
        {
            query = query.Where(entry => entry.UserId == id);
        }

        return await query
            .OrderByDescending(entry => entry.OccurredAtUtc)
            .ThenByDescending(entry => entry.Id)
            .ToListAsync(cancellationToken);
    }
}
