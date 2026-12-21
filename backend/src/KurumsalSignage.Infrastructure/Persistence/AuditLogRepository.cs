using KurumsalSignage.Application.Audit.Abstractions;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Domain.Audit;
using Microsoft.EntityFrameworkCore;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class AuditLogRepository : IAuditLogRepository
{
    private readonly SignageDbContext _db;

    public AuditLogRepository(SignageDbContext db) => _db = db;

    public async Task AppendAsync(AuditLogEntry entry, CancellationToken cancellationToken)
    {
        _db.AuditLogEntries.Add(entry);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (PostgresConflict.IsConflict(exception))
        {
            _db.ChangeTracker.Clear();
            throw new SignageConflictException("Denetim kaydı çakıştı.", exception);
        }
    }

    public async Task<IReadOnlyList<AuditLogEntry>> ListAsync(
        string? action,
        string? entityType,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtcExclusive,
        int offset,
        int limit,
        CancellationToken cancellationToken) =>
        await Filtered(action, entityType, fromUtc, toUtcExclusive)
            .OrderByDescending(entry => entry.OccurredAtUtc)
            .ThenByDescending(entry => entry.Id)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public Task<int> CountAsync(
        string? action,
        string? entityType,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtcExclusive,
        CancellationToken cancellationToken) =>
        Filtered(action, entityType, fromUtc, toUtcExclusive).CountAsync(cancellationToken);

    private IQueryable<AuditLogEntry> Filtered(
        string? action,
        string? entityType,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtcExclusive)
    {
        var query = _db.AuditLogEntries.AsNoTracking();
        if (action is not null)
        {
            query = query.Where(entry => entry.Action == action);
        }

        if (entityType is not null)
        {
            query = query.Where(entry => entry.EntityType == entityType);
        }

        if (fromUtc is { } from)
        {
            query = query.Where(entry => entry.OccurredAtUtc >= from);
        }

        if (toUtcExclusive is { } toExclusive)
        {
            query = query.Where(entry => entry.OccurredAtUtc < toExclusive);
        }

        return query;
    }
}
