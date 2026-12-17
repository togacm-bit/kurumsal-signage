using KurumsalSignage.Application.Signage;
using KurumsalSignage.Application.Signage.Abstractions;
using KurumsalSignage.Domain.Signage;
using Microsoft.EntityFrameworkCore;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class SignageContentRepository : ISignageContentRepository
{
    private readonly SignageDbContext _db;

    public SignageContentRepository(SignageDbContext db) => _db = db;

    public async Task<IReadOnlyList<SignageContent>> ListAsync(CancellationToken cancellationToken) =>
        await _db.SignageContents
            .OrderBy(content => content.SortOrder)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SignageContent>> ListActiveAsync(CancellationToken cancellationToken) =>
        await _db.SignageContents
            .Where(content => content.IsActive)
            .OrderBy(content => content.SortOrder)
            .ToListAsync(cancellationToken);

    public Task<SignageContent?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        _db.SignageContents.FirstOrDefaultAsync(content => content.Id == id, cancellationToken);

    public async Task<int> GetMaxSortOrderAsync(CancellationToken cancellationToken) =>
        await _db.SignageContents.MaxAsync(content => (int?)content.SortOrder, cancellationToken) ?? 0;

    public void Add(SignageContent content) => _db.SignageContents.Add(content);

    public void Remove(SignageContent content) => _db.SignageContents.Remove(content);

    public async Task ReorderAsync(IReadOnlyList<SignageContent> orderedContents, CancellationToken cancellationToken)
    {
        try
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

            // İki fazlı güncelleme: benzersiz sort_order indeksi nedeniyle önce geçici yüksek değerler,
            // sonra nihai 1..n değerleri. Aynı transaction içinde olduğundan kısıt her adımda geçerli kalır.
            var offset = orderedContents.Count + 1;
            for (var index = 0; index < orderedContents.Count; index++)
            {
                orderedContents[index].ChangeSortOrder(index + 1 + offset);
            }

            await _db.SaveChangesAsync(cancellationToken);

            for (var index = 0; index < orderedContents.Count; index++)
            {
                orderedContents[index].ChangeSortOrder(index + 1);
            }

            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when (PostgresConflict.IsConflict(exception))
        {
            _db.ChangeTracker.Clear();
            throw new SignageConflictException("Signage içerik sıralaması çakıştı.", exception);
        }
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (PostgresConflict.IsConflict(exception))
        {
            _db.ChangeTracker.Clear();
            throw new SignageConflictException("Signage içerik kaydı çakıştı.", exception);
        }
    }
}
