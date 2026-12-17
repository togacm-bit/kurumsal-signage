using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.Application.Signage.Abstractions;

public interface ISignageContentRepository
{
    /// <summary>Tüm içerikler sıra numarasına göre artan düzende.</summary>
    Task<IReadOnlyList<SignageContent>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Yalnız aktif içerikler sıra numarasına göre artan düzende (ekran payload'u).</summary>
    Task<IReadOnlyList<SignageContent>> ListActiveAsync(CancellationToken cancellationToken);

    Task<SignageContent?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<int> GetMaxSortOrderAsync(CancellationToken cancellationToken);

    void Add(SignageContent content);

    void Remove(SignageContent content);

    /// <summary>
    /// Verilen sırayla 1..n yeniden numaralandırır; benzersiz <c>sort_order</c> indeksi iki fazlı
    /// (geçici yüksek değerler → nihai değerler) tek transaction içinde korunur.
    /// </summary>
    Task ReorderAsync(IReadOnlyList<SignageContent> orderedContents, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
