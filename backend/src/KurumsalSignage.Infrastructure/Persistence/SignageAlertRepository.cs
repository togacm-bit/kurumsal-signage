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

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        _db.SaveChangesAsync(cancellationToken);
}
