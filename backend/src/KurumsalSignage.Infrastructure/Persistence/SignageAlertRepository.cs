using KurumsalSignage.Application.Signage;
using KurumsalSignage.Application.Signage.Abstractions;
using KurumsalSignage.Domain.Signage;
using Microsoft.EntityFrameworkCore;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class SignageAlertRepository : ISignageAlertRepository
{
    private readonly SignageDbContext _db;

    public SignageAlertRepository(SignageDbContext db) => _db = db;

    public Task<SignageAlert?> FindAsync(CancellationToken cancellationToken) =>
        _db.SignageAlerts.FirstOrDefaultAsync(alert => alert.Id == SignageAlert.SingletonId, cancellationToken);

    public void Add(SignageAlert alert) => _db.SignageAlerts.Add(alert);

    public void Remove(SignageAlert alert) => _db.SignageAlerts.Remove(alert);

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (PostgresConflict.IsConflict(exception))
        {
            _db.ChangeTracker.Clear();
            throw new SignageConflictException("Aktif uyarı kaydı çakıştı.", exception);
        }
    }
}
