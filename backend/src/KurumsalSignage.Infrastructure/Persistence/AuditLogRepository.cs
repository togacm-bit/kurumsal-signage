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
}
